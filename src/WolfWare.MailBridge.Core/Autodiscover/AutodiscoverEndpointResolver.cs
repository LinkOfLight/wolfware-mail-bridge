using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Autodiscover;

internal sealed record DiscoveredCandidate(
    ServerEndpoint? Imap,
    ServerEndpoint? Smtp,
    string? Username,
    string? WebmailUrl,
    string Source);

internal sealed class AutodiscoverEndpointResolver
{
    private const int MaxOutlookRedirects = 2;

    private readonly IDnsLookupClient _dns;
    private readonly IAutoconfigHttpClient _http;
    private readonly IMailConnectionProbe _probe;

    public AutodiscoverEndpointResolver(
        IDnsLookupClient dns,
        IAutoconfigHttpClient http,
        IMailConnectionProbe probe)
    {
        _dns = dns;
        _http = http;
        _probe = probe;
    }

    public async Task<List<DiscoveredCandidate>> DiscoverOutlookCandidatesAsync(
        string domain,
        string email,
        IReadOnlyList<SrvRecord> autodiscoverSrv,
        string sourceLabel,
        List<string> steps,
        CancellationToken cancellationToken)
    {
        List<DiscoveredCandidate> results = [];
        HashSet<string> visitedUrls = new(StringComparer.OrdinalIgnoreCase);
        List<Uri> urls = BuildOutlookInitialUrls(domain, autodiscoverSrv);
        string requestXml = OutlookAutodiscoverXmlParser.BuildRequestXml(email);

        Task<(Uri Url, string? Xml)>[] fetches = urls
            .Where(u => visitedUrls.Add(u.AbsoluteUri))
            .Select(async u => (Url: u, Xml: await _http.PostXmlAsync(u, requestXml, cancellationToken).ConfigureAwait(false)))
            .ToArray();

        (Uri Url, string? Xml)[] responses = await Task.WhenAll(fetches).ConfigureAwait(false);
        foreach ((Uri url, string? xml) in responses)
        {
            await CollectOutlookResponseAsync(
                url,
                xml,
                email,
                requestXml,
                sourceLabel,
                visitedUrls,
                remainingRedirects: MaxOutlookRedirects,
                allowEmailRedirect: true,
                results,
                steps,
                cancellationToken).ConfigureAwait(false);
        }

        if (results.Count == 0)
        {
            Uri? redirected = await _http
                .ResolveHttpsRedirectAsync(new Uri($"http://autodiscover.{domain}/autodiscover/autodiscover.xml"), cancellationToken)
                .ConfigureAwait(false);

            if (redirected is not null && visitedUrls.Add(redirected.AbsoluteUri))
            {
                string? redirectedXml = await _http.PostXmlAsync(redirected, requestXml, cancellationToken).ConfigureAwait(false);
                await CollectOutlookResponseAsync(
                    redirected,
                    redirectedXml,
                    email,
                    requestXml,
                    sourceLabel,
                    visitedUrls,
                    remainingRedirects: MaxOutlookRedirects - 1,
                    allowEmailRedirect: true,
                    results,
                    steps,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        return results;
    }

    public async Task<List<DiscoveredCandidate>> DiscoverMozillaAutoconfigCandidatesAsync(
        string domain,
        string email,
        IReadOnlyList<string> mxHosts,
        bool useIspdbFallback,
        string sourceLabel,
        List<string> steps,
        CancellationToken cancellationToken)
    {
        List<Uri> urls =
        [
            new Uri($"https://autoconfig.{domain}/mail/config-v1.1.xml?emailaddress={Uri.EscapeDataString(email)}"),
            new Uri($"https://{domain}/.well-known/autoconfig/mail/config-v1.1.xml"),
        ];

        if (useIspdbFallback)
        {
            urls.Add(new Uri($"https://autoconfig.thunderbird.net/v1.1/{Uri.EscapeDataString(domain)}"));

            string? mxRoot = ExtractDistinctMxRootDomain(domain, mxHosts);
            if (!string.IsNullOrWhiteSpace(mxRoot))
            {
                urls.Add(new Uri($"https://autoconfig.thunderbird.net/v1.1/{Uri.EscapeDataString(mxRoot)}"));
            }
        }

        Task<(Uri Url, string? Xml)>[] fetches = urls
            .Select(async u => (Url: u, Xml: await _http.GetXmlAsync(u, cancellationToken).ConfigureAwait(false)))
            .ToArray();

        (Uri Url, string? Xml)[] responses = await Task.WhenAll(fetches).ConfigureAwait(false);
        List<DiscoveredCandidate> results = [];

        foreach ((Uri url, string? xml) in responses)
        {
            AddParsedMozillaAutoconfig(url, xml, email, sourceLabel, results, steps);
        }

        if (results.Count == 0)
        {
            Uri? redirected = await _http
                .ResolveHttpsRedirectAsync(new Uri($"http://autoconfig.{domain}/mail/config-v1.1.xml"), cancellationToken)
                .ConfigureAwait(false);

            if (redirected is not null)
            {
                string? redirectedXml = await _http.GetXmlAsync(redirected, cancellationToken).ConfigureAwait(false);
                AddParsedMozillaAutoconfig(redirected, redirectedXml, email, sourceLabel, results, steps);
            }
        }

        return results;
    }

    public async Task<List<(ServerEndpoint Imap, ServerEndpoint Smtp)>> DiscoverTlsProbedPairsAsync(
        string domain,
        IReadOnlyList<string> mxHosts,
        List<string> steps,
        CancellationToken cancellationToken)
    {
        string? mailCname = await _dns.QueryCnameAsync($"mail.{domain}", cancellationToken).ConfigureAwait(false);
        string? mxRoot = ExtractDistinctMxRootDomain(domain, mxHosts);
        string[] mxDerivedImap = string.IsNullOrWhiteSpace(mxRoot) ? [] : [$"imap.{mxRoot}", $"mail.{mxRoot}"];
        string[] mxDerivedSmtp = string.IsNullOrWhiteSpace(mxRoot) ? [] : [$"smtp.{mxRoot}", $"mail.{mxRoot}"];

        List<string> imapHosts = BuildUniquePublicHosts([$"mail.{domain}", $"imap.{domain}", $"correo.{domain}"], mailCname, mxHosts, mxDerivedImap);
        List<string> smtpHosts = BuildUniquePublicHosts([$"mail.{domain}", $"smtp.{domain}", $"correo.{domain}"], mailCname, mxHosts, mxDerivedSmtp);

        Task<List<ServerEndpoint>> imapTask = ProbeReachableEndpointsAsync(imapHosts, 993, 143, isImap: true, cancellationToken);
        Task<List<ServerEndpoint>> smtpTask = ProbeReachableEndpointsAsync(smtpHosts, 465, 587, isImap: false, cancellationToken);
        await Task.WhenAll(imapTask, smtpTask).ConfigureAwait(false);

        List<ServerEndpoint> reachableImap = imapTask.Result;
        List<ServerEndpoint> reachableSmtp = smtpTask.Result;
        if (reachableImap.Count == 0 || reachableSmtp.Count == 0)
        {
            return [];
        }

        List<(ServerEndpoint Imap, ServerEndpoint Smtp)> pairs = [];
        ServerEndpoint primaryImap = reachableImap[0];
        ServerEndpoint primarySmtp = reachableSmtp.FirstOrDefault(
            s => string.Equals(s.Host, primaryImap.Host, StringComparison.OrdinalIgnoreCase) && s.Security == MailSecurityMode.SslTls)
            ?? reachableSmtp.FirstOrDefault(s => string.Equals(s.Host, primaryImap.Host, StringComparison.OrdinalIgnoreCase))
            ?? reachableSmtp[0];

        pairs.Add((primaryImap, primarySmtp));
        steps.Add($"TLS IMAP -> {primaryImap.Host}:{primaryImap.Port}");
        steps.Add($"TLS SMTP -> {primarySmtp.Host}:{primarySmtp.Port}");

        // Segundo candidato alternativo por si el primer host/puerto acepta TLS pero requiere otro host o modo de cifrado
        ServerEndpoint? altImap = reachableImap.FirstOrDefault(i => i != primaryImap);
        ServerEndpoint? altSmtp = reachableSmtp.FirstOrDefault(s => s != primarySmtp);
        if (altImap is not null || altSmtp is not null)
        {
            ServerEndpoint secondImap = altImap ?? primaryImap;
            ServerEndpoint secondSmtp = altSmtp is not null
                ? reachableSmtp.FirstOrDefault(s => string.Equals(s.Host, secondImap.Host, StringComparison.OrdinalIgnoreCase) && s != primarySmtp)
                    ?? altSmtp
                : primarySmtp;

            if (secondImap != primaryImap || secondSmtp != primarySmtp)
            {
                pairs.Add((secondImap, secondSmtp));
            }
        }

        return pairs;
    }

    public static ServerEndpoint? PickSafeSrvEndpoint(IReadOnlyList<SrvRecord> records, MailSecurityMode mode)
    {
        foreach (SrvRecord rec in records)
        {
            if (WebmailUrlValidator.IsValidPublicMailHost(rec.Target) && rec.Port is >= 1 and <= 65535)
            {
                return new ServerEndpoint(rec.Target.Trim().TrimEnd('.'), rec.Port, mode);
            }
        }

        return null;
    }

    private async Task CollectOutlookResponseAsync(
        Uri sourceUrl,
        string? xml,
        string email,
        string requestXml,
        string sourceLabel,
        HashSet<string> visitedUrls,
        int remainingRedirects,
        bool allowEmailRedirect,
        List<DiscoveredCandidate> results,
        List<string> steps,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return;
        }

        ParsedOutlookAutodiscover? parsed = OutlookAutodiscoverXmlParser.Parse(xml, email);
        if (parsed is null)
        {
            return;
        }

        if (parsed.RedirectUrl is not null)
        {
            if (remainingRedirects > 0 && visitedUrls.Add(parsed.RedirectUrl.AbsoluteUri))
            {
                string? redirectedXml = await _http.PostXmlAsync(parsed.RedirectUrl, requestXml, cancellationToken).ConfigureAwait(false);
                await CollectOutlookResponseAsync(
                    parsed.RedirectUrl,
                    redirectedXml,
                    email,
                    requestXml,
                    sourceLabel,
                    visitedUrls,
                    remainingRedirects - 1,
                    allowEmailRedirect,
                    results,
                    steps,
                    cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        if (!string.IsNullOrWhiteSpace(parsed.RedirectEmail))
        {
            if (allowEmailRedirect
                && MailAutodiscoverService.TrySplitEmail(parsed.RedirectEmail, out string nextEmail, out _, out string nextDomain))
            {
                IReadOnlyList<SrvRecord> nextSrv = await _dns
                    .QuerySrvAsync($"_autodiscover._tcp.{nextDomain}", cancellationToken)
                    .ConfigureAwait(false);
                string nextRequestXml = OutlookAutodiscoverXmlParser.BuildRequestXml(nextEmail);
                foreach (Uri nextUrl in BuildOutlookInitialUrls(nextDomain, nextSrv))
                {
                    if (!visitedUrls.Add(nextUrl.AbsoluteUri))
                    {
                        continue;
                    }

                    string? nextXml = await _http.PostXmlAsync(nextUrl, nextRequestXml, cancellationToken).ConfigureAwait(false);
                    await CollectOutlookResponseAsync(
                        nextUrl,
                        nextXml,
                        nextEmail,
                        nextRequestXml,
                        sourceLabel,
                        visitedUrls,
                        remainingRedirects,
                        allowEmailRedirect: false,
                        results,
                        steps,
                        cancellationToken).ConfigureAwait(false);
                }
            }

            return;
        }

        if (parsed.Imap is not null || parsed.Smtp is not null)
        {
            steps.Add($"Outlook Autodiscover ({sourceUrl.Host})");
            results.Add(new DiscoveredCandidate(parsed.Imap, parsed.Smtp, parsed.ResolvedUsername, WebmailUrl: null, sourceLabel));
        }
    }

    private static List<Uri> BuildOutlookInitialUrls(string domain, IReadOnlyList<SrvRecord> srvRecords)
    {
        List<Uri> urls = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        foreach (SrvRecord rec in srvRecords)
        {
            string target = rec.Target.Trim().TrimEnd('.');
            if (!WebmailUrlValidator.IsValidPublicMailHost(target) || rec.Port is < 1 or > 65535)
            {
                continue;
            }

            string raw = rec.Port == 443
                ? $"https://{target}/autodiscover/autodiscover.xml"
                : $"https://{target}:{rec.Port}/autodiscover/autodiscover.xml";
            if (Uri.TryCreate(raw, UriKind.Absolute, out Uri? uri) && seen.Add(uri.AbsoluteUri))
            {
                urls.Add(uri);
            }
        }

        foreach (string raw in new[]
        {
            $"https://autodiscover.{domain}/autodiscover/autodiscover.xml",
            $"https://{domain}/autodiscover/autodiscover.xml",
        })
        {
            if (Uri.TryCreate(raw, UriKind.Absolute, out Uri? uri) && seen.Add(uri.AbsoluteUri))
            {
                urls.Add(uri);
            }
        }

        return urls;
    }

    private static void AddParsedMozillaAutoconfig(
        Uri url,
        string? xml,
        string email,
        string sourceLabel,
        List<DiscoveredCandidate> results,
        List<string> steps)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return;
        }

        ParsedAutoconfig? parsed = AutoconfigXmlParser.Parse(xml, email);
        if (parsed is null)
        {
            return;
        }

        steps.Add($"Autoconfig XML ({url.Host})");
        results.Add(new DiscoveredCandidate(parsed.Imap, parsed.Smtp, parsed.ResolvedUsername, parsed.WebmailUrl, sourceLabel));
    }

    private async Task<List<ServerEndpoint>> ProbeReachableEndpointsAsync(
        List<string> hosts,
        int sslPort,
        int startTlsPort,
        bool isImap,
        CancellationToken cancellationToken)
    {
        List<ServerEndpoint> candidates = [];
        foreach (string host in hosts)
        {
            candidates.Add(new ServerEndpoint(host, sslPort, MailSecurityMode.SslTls));
            candidates.Add(new ServerEndpoint(host, startTlsPort, MailSecurityMode.StartTls));
        }

        using SemaphoreSlim gate = new(4, 4);
        Task<(int Index, ServerEndpoint Endpoint, bool Reachable)>[] tasks = candidates
            .Select(async (ep, idx) =>
            {
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    bool ok = isImap
                        ? await _probe.ProbeImapEndpointAsync(ep, cancellationToken).ConfigureAwait(false)
                        : await _probe.ProbeSmtpEndpointAsync(ep, cancellationToken).ConfigureAwait(false);
                    return (idx, ep, ok);
                }
                finally
                {
                    gate.Release();
                }
            })
            .ToArray();

        (int Index, ServerEndpoint Endpoint, bool Reachable)[] probed = await Task.WhenAll(tasks).ConfigureAwait(false);
        return probed.Where(r => r.Reachable).OrderBy(r => r.Index).Select(r => r.Endpoint).ToList();
    }

    private static List<string> BuildUniquePublicHosts(
        string[] primary,
        string? cnameTarget,
        IReadOnlyList<string> mxHosts,
        string[] mxDerivedHosts)
    {
        List<string> result = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        IEnumerable<string?> allCandidates = primary
            .Concat([cnameTarget])
            .Concat(mxHosts.Take(2))
            .Concat(mxDerivedHosts);

        foreach (string? rawHost in allCandidates)
        {
            string normalized = rawHost?.Trim().TrimEnd('.') ?? string.Empty;
            if (WebmailUrlValidator.IsValidPublicMailHost(normalized) && seen.Add(normalized))
            {
                result.Add(normalized);
            }
        }

        return result;
    }

    private static string? ExtractDistinctMxRootDomain(string domain, IReadOnlyList<string> mxHosts)
    {
        string? primaryMx = mxHosts.FirstOrDefault(WebmailUrlValidator.IsValidPublicMailHost);
        if (string.IsNullOrWhiteSpace(primaryMx))
        {
            return null;
        }

        string[] labels = primaryMx.Trim().TrimEnd('.').ToLowerInvariant().Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (labels.Length < 2)
        {
            return null;
        }

        string candidateRoot = labels.Length >= 3 && labels[^1].Length == 2 && labels[^2].Length <= 3
            ? $"{labels[^3]}.{labels[^2]}.{labels[^1]}"
            : $"{labels[^2]}.{labels[^1]}";

        return !string.Equals(candidateRoot, domain, StringComparison.OrdinalIgnoreCase)
            && WebmailUrlValidator.IsValidPublicMailHost(candidateRoot)
            ? candidateRoot
            : null;
    }
}
