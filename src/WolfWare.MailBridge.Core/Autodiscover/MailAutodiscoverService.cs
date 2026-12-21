using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Autodiscover;

public sealed class MailAutodiscoverService
{
    private readonly IDnsLookupClient _dns;
    private readonly IAutoconfigHttpClient _http;
    private readonly IMailConnectionProbe _probe;
    private readonly AutodiscoverEndpointResolver _resolver;

    public MailAutodiscoverService(
        IDnsLookupClient dns,
        IAutoconfigHttpClient http,
        IMailConnectionProbe probe)
    {
        _dns = dns ?? throw new ArgumentNullException(nameof(dns));
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _resolver = new AutodiscoverEndpointResolver(_dns, _http, _probe);
    }

    public async Task<AutodiscoverResult> DiscoverAndVerifyAsync(
        AutodiscoverRequest request,
        IProgress<AutodiscoverProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!TrySplitEmail(request.EmailAddress, out string email, out string localPart, out string domain))
        {
            return CreateValidationFailure(null, AppLocalization.Get("Discover_InvalidEmail"));
        }

        if (string.IsNullOrEmpty(request.Password))
        {
            return CreateValidationFailure(email, AppLocalization.Get("Discover_MissingPassword"));
        }

        DiscoveryRun run = new(localPart, domain, request.Password, progress);

        // Prefetch DNS en paralelo: SRV RFC 6186, SRV Outlook Autodiscover y registros MX en una sola ronda
        run.Report("DNS", AppLocalization.Format("Discover_StepDns", domain));
        DnsSnapshot dnsSnapshot = await FetchDnsSnapshotAsync(domain, cancellationToken).ConfigureAwait(false);

        // Fase 1: DNS SRV RFC 6186 (_imaps/_imap + _submissions/_submission)
        (ServerEndpoint? srvImap, ServerEndpoint? srvSmtp) = ExtractRfc6186Srv(dnsSnapshot, run.Steps);
        ServerEndpoint? partialImap = srvImap;
        ServerEndpoint? partialSmtp = srvSmtp;
        string? knownWebmail = null;
        string? knownUser = null;

        if (srvImap is not null && srvSmtp is not null)
        {
            AutodiscoverResult? verified = await VerifyAndRecordAsync(
                run,
                srvImap,
                srvSmtp,
                email,
                AppLocalization.Get("Discover_SourceDnsSrv"),
                webmailUrl: null,
                isAuthoritative: true,
                isLiveTlsProbe: false,
                cancellationToken).ConfigureAwait(false);
            if (verified is not null)
            {
                return verified;
            }
        }

        // Fase 2: Protocolo Microsoft / Outlook Autodiscover (_autodiscover._tcp + POX XML + redirecciones HTTPS)
        run.Report("Outlook", AppLocalization.Format("Discover_StepOutlook", domain));
        string outlookSource = AppLocalization.Get("Discover_SourceOutlookAutodiscover");
        List<DiscoveredCandidate> outlookCandidates = await _resolver
            .DiscoverOutlookCandidatesAsync(domain, email, dnsSnapshot.AutodiscoverSrv, outlookSource, run.Steps, cancellationToken)
            .ConfigureAwait(false);

        foreach (DiscoveredCandidate candidate in outlookCandidates)
        {
            partialImap ??= candidate.Imap;
            partialSmtp ??= candidate.Smtp;
            knownUser ??= candidate.Username;

            ServerEndpoint? imap = candidate.Imap ?? partialImap;
            ServerEndpoint? smtp = candidate.Smtp ?? partialSmtp;
            if (imap is null || smtp is null)
            {
                continue;
            }

            AutodiscoverResult? verified = await VerifyAndRecordAsync(
                run,
                imap,
                smtp,
                candidate.Username ?? email,
                candidate.Source,
                candidate.WebmailUrl,
                isAuthoritative: true,
                isLiveTlsProbe: false,
                cancellationToken).ConfigureAwait(false);
            if (verified is not null)
            {
                return verified;
            }
        }

        // Fase 3: Mozilla Thunderbird Autoconfig XML (subdominio, .well-known, ISPDB dominio y raíz MX)
        // Si un archivo XML está obsoleto tras una migración y falla el login, continúa hacia el sondeo TLS en vivo.
        run.Report("Autoconfig", AppLocalization.Format("Discover_StepAutoconfig", domain));
        string autoconfigSource = AppLocalization.Get("Discover_SourceAutoconfig");
        List<DiscoveredCandidate> autoconfigCandidates = await _resolver
            .DiscoverMozillaAutoconfigCandidatesAsync(domain, email, dnsSnapshot.MxHosts, request.UseIspdbFallback, autoconfigSource, run.Steps, cancellationToken)
            .ConfigureAwait(false);

        foreach (DiscoveredCandidate candidate in autoconfigCandidates)
        {
            partialImap ??= candidate.Imap;
            partialSmtp ??= candidate.Smtp;
            knownUser ??= candidate.Username;
            knownWebmail ??= candidate.WebmailUrl;

            ServerEndpoint? imap = candidate.Imap ?? partialImap;
            ServerEndpoint? smtp = candidate.Smtp ?? partialSmtp;
            if (imap is null || smtp is null)
            {
                continue;
            }

            AutodiscoverResult? verified = await VerifyAndRecordAsync(
                run,
                imap,
                smtp,
                candidate.Username ?? knownUser ?? email,
                candidate.Source,
                candidate.WebmailUrl ?? knownWebmail,
                isAuthoritative: false,
                isLiveTlsProbe: false,
                cancellationToken).ConfigureAwait(false);
            if (verified is not null)
            {
                return verified;
            }
        }

        // Fase 4: Sondeo TLS en vivo sobre DNS real (mail., imap., smtp., correo., CNAME real y MX)
        run.Report("TLS", AppLocalization.Format("Discover_StepTlsProbe", domain));
        string tlsSource = AppLocalization.Get("Discover_SourceTlsProbe");
        List<(ServerEndpoint Imap, ServerEndpoint Smtp)> probedPairs = await _resolver
            .DiscoverTlsProbedPairsAsync(domain, dnsSnapshot.MxHosts, run.Steps, cancellationToken)
            .ConfigureAwait(false);

        foreach ((ServerEndpoint probedImap, ServerEndpoint probedSmtp) in probedPairs)
        {
            partialImap ??= probedImap;
            partialSmtp ??= probedSmtp;

            AutodiscoverResult? verified = await VerifyAndRecordAsync(
                run,
                probedImap,
                probedSmtp,
                knownUser ?? email,
                tlsSource,
                knownWebmail,
                isAuthoritative: false,
                isLiveTlsProbe: true,
                cancellationToken).ConfigureAwait(false);
            if (verified is not null)
            {
                return verified;
            }
        }

        // Preferir fallo de fuente autoritativa (SRV/Outlook) > servidor TLS alcanzable en vivo > XML potencialmente obsoleto
        AutodiscoverResult? bestFailure = run.AuthoritativeFailure ?? run.LiveTlsFailure ?? run.AutoconfigFailure;
        if (bestFailure is not null)
        {
            return bestFailure;
        }

        return new AutodiscoverResult(
            Succeeded: false,
            CredentialsVerified: false,
            DiscoverySource: AppLocalization.Get("Discover_SourceNotDetected"),
            Imap: partialImap,
            Smtp: partialSmtp,
            Username: knownUser ?? email,
            WebmailUrl: knownWebmail,
            Message: AppLocalization.Get("Discover_NotFoundManual"),
            AttemptedSteps: run.Steps);
    }

    public static bool TrySplitEmail(string? rawEmail, out string email, out string localPart, out string domain)
    {
        email = string.Empty;
        localPart = string.Empty;
        domain = string.Empty;

        if (string.IsNullOrWhiteSpace(rawEmail))
        {
            return false;
        }

        string trimmed = rawEmail.Trim();
        int atIndex = trimmed.IndexOf('@', StringComparison.Ordinal);
        if (atIndex <= 0 || atIndex != trimmed.LastIndexOf('@') || atIndex >= trimmed.Length - 1)
        {
            return false;
        }

        string dom = trimmed[(atIndex + 1)..].ToLowerInvariant();
        if (!dom.Contains('.', StringComparison.Ordinal)
            || dom.StartsWith('.')
            || dom.EndsWith('.')
            || dom.Any(char.IsWhiteSpace)
            || !WebmailUrlValidator.IsValidPublicMailHost(dom))
        {
            return false;
        }

        email = trimmed;
        localPart = trimmed[..atIndex];
        domain = dom;
        return true;
    }

    private async Task<DnsSnapshot> FetchDnsSnapshotAsync(string domain, CancellationToken cancellationToken)
    {
        Task<IReadOnlyList<SrvRecord>> imapsTask = _dns.QuerySrvAsync($"_imaps._tcp.{domain}", cancellationToken);
        Task<IReadOnlyList<SrvRecord>> imapTask = _dns.QuerySrvAsync($"_imap._tcp.{domain}", cancellationToken);
        Task<IReadOnlyList<SrvRecord>> submissionsTask = _dns.QuerySrvAsync($"_submissions._tcp.{domain}", cancellationToken);
        Task<IReadOnlyList<SrvRecord>> submissionTask = _dns.QuerySrvAsync($"_submission._tcp.{domain}", cancellationToken);
        Task<IReadOnlyList<SrvRecord>> autodiscoverTask = _dns.QuerySrvAsync($"_autodiscover._tcp.{domain}", cancellationToken);
        Task<IReadOnlyList<string>> mxTask = _dns.QueryMxAsync(domain, cancellationToken);

        await Task.WhenAll(imapsTask, imapTask, submissionsTask, submissionTask, autodiscoverTask, mxTask).ConfigureAwait(false);
        return new DnsSnapshot(
            imapsTask.Result,
            imapTask.Result,
            submissionsTask.Result,
            submissionTask.Result,
            autodiscoverTask.Result,
            mxTask.Result);
    }

    private static (ServerEndpoint? Imap, ServerEndpoint? Smtp) ExtractRfc6186Srv(DnsSnapshot dns, List<string> steps)
    {
        ServerEndpoint? imap = AutodiscoverEndpointResolver.PickSafeSrvEndpoint(dns.ImapsSrv, MailSecurityMode.SslTls)
            ?? AutodiscoverEndpointResolver.PickSafeSrvEndpoint(dns.ImapSrv, MailSecurityMode.StartTls);
        if (imap is not null)
        {
            steps.Add($"DNS SRV IMAP -> {imap.Host}:{imap.Port}");
        }

        ServerEndpoint? smtp = AutodiscoverEndpointResolver.PickSafeSrvEndpoint(dns.SubmissionsSrv, MailSecurityMode.SslTls)
            ?? AutodiscoverEndpointResolver.PickSafeSrvEndpoint(dns.SubmissionSrv, MailSecurityMode.StartTls);
        if (smtp is not null)
        {
            steps.Add($"DNS SRV SMTP -> {smtp.Host}:{smtp.Port}");
        }

        return (imap, smtp);
    }

    private async Task<AutodiscoverResult?> VerifyAndRecordAsync(
        DiscoveryRun run,
        ServerEndpoint imap,
        ServerEndpoint smtp,
        string primaryUsername,
        string source,
        string? webmailUrl,
        bool isAuthoritative,
        bool isLiveTlsProbe,
        CancellationToken cancellationToken)
    {
        string pairKey = $"{imap.Host}:{imap.Port}:{imap.Security}|{smtp.Host}:{smtp.Port}:{smtp.Security}|{primaryUsername}";
        if (!run.TriedPairs.Add(pairKey))
        {
            return null;
        }

        run.Report("IMAP/SMTP", AppLocalization.Get("Discover_StepVerify"));

        ConnectionTestResult test = await _probe
            .TestCredentialsAsync(imap, smtp, primaryUsername, run.Password, cancellationToken)
            .ConfigureAwait(false);

        string verifiedUsername = primaryUsername;
        if (!test.Succeeded && !string.Equals(primaryUsername, run.LocalPart, StringComparison.OrdinalIgnoreCase))
        {
            ConnectionTestResult fallbackTest = await _probe
                .TestCredentialsAsync(imap, smtp, run.LocalPart, run.Password, cancellationToken)
                .ConfigureAwait(false);

            if (fallbackTest.Succeeded)
            {
                test = fallbackTest;
                verifiedUsername = run.LocalPart;
            }
        }

        // Si un protocolo autentica y el otro falla (p. ej. puerto 465 bloqueado por ISP o servidor en 587 STARTTLS),
        // probar automáticamente el puerto/cifrado estándar alternativo en el mismo servidor.
        if (!test.Succeeded && test.ImapSucceeded != test.SmtpSucceeded)
        {
            ServerEndpoint altImap = test.ImapSucceeded ? imap : FlipStandardEndpoint(imap, isImap: true);
            ServerEndpoint altSmtp = test.SmtpSucceeded ? smtp : FlipStandardEndpoint(smtp, isImap: false);
            if (altImap != imap || altSmtp != smtp)
            {
                ConnectionTestResult healedTest = await _probe
                    .TestCredentialsAsync(altImap, altSmtp, verifiedUsername, run.Password, cancellationToken)
                    .ConfigureAwait(false);

                if (healedTest.Succeeded)
                {
                    imap = altImap;
                    smtp = altSmtp;
                    test = healedTest;
                }
            }
        }

        run.Steps.Add($"IMAP/SMTP ({imap.Host}:{imap.Port} / {smtp.Host}:{smtp.Port}, {verifiedUsername}): {(test.Succeeded ? "OK" : "Error")}");

        if (!test.Succeeded)
        {
            AutodiscoverResult failure = new(
                Succeeded: false,
                CredentialsVerified: false,
                DiscoverySource: source,
                Imap: imap,
                Smtp: smtp,
                Username: verifiedUsername,
                WebmailUrl: webmailUrl,
                Message: test.Message,
                AttemptedSteps: run.Steps.ToArray());

            if (isAuthoritative)
            {
                run.AuthoritativeFailure ??= failure;
            }
            else if (isLiveTlsProbe)
            {
                run.LiveTlsFailure ??= failure;
            }
            else
            {
                run.AutoconfigFailure ??= failure;
            }

            return null;
        }

        string? resolvedWebmail = webmailUrl;
        if (string.IsNullOrWhiteSpace(resolvedWebmail))
        {
            run.Report("Webmail", AppLocalization.Format("Discover_StepWebmail", run.Domain));
            resolvedWebmail = await TryDiscoverWebmailAsync(run.Domain, run.Steps, cancellationToken).ConfigureAwait(false);
        }

        return new AutodiscoverResult(
            Succeeded: true,
            CredentialsVerified: true,
            DiscoverySource: source,
            Imap: imap,
            Smtp: smtp,
            Username: verifiedUsername,
            WebmailUrl: resolvedWebmail,
            Message: AppLocalization.Format("Discover_Success", source),
            AttemptedSteps: run.Steps);
    }

    private async Task<string?> TryDiscoverWebmailAsync(
        string domain,
        List<string> steps,
        CancellationToken cancellationToken)
    {
        Uri[] candidates =
        [
            new Uri($"https://webmail.{domain}/"),
            new Uri($"https://mail.{domain}/"),
            new Uri($"https://{domain}/webmail"),
        ];

        Task<Uri?>[] tasks = candidates.Select(c => _http.ProbeWebmailAsync(c, cancellationToken)).ToArray();
        Uri?[] resolved = await Task.WhenAll(tasks).ConfigureAwait(false);
        Uri? match = resolved.FirstOrDefault(u => u is not null);
        if (match is not null)
        {
            steps.Add($"Webmail -> {match.AbsoluteUri}");
            return match.AbsoluteUri;
        }

        return null;
    }

    private static ServerEndpoint FlipStandardEndpoint(ServerEndpoint endpoint, bool isImap)
    {
        int sslPort = isImap ? 993 : 465;
        int startTlsPort = isImap ? 143 : 587;

        return endpoint.Security == MailSecurityMode.SslTls && endpoint.Port == sslPort
            ? new ServerEndpoint(endpoint.Host, startTlsPort, MailSecurityMode.StartTls)
            : endpoint.Security == MailSecurityMode.StartTls && endpoint.Port == startTlsPort
                ? new ServerEndpoint(endpoint.Host, sslPort, MailSecurityMode.SslTls)
                : endpoint;
    }

    private static AutodiscoverResult CreateValidationFailure(string? username, string message) =>
        new(
            Succeeded: false,
            CredentialsVerified: false,
            DiscoverySource: AppLocalization.Get("Discover_SourceValidation"),
            Imap: null,
            Smtp: null,
            Username: username,
            WebmailUrl: null,
            Message: message,
            AttemptedSteps: []);

    private sealed record DnsSnapshot(
        IReadOnlyList<SrvRecord> ImapsSrv,
        IReadOnlyList<SrvRecord> ImapSrv,
        IReadOnlyList<SrvRecord> SubmissionsSrv,
        IReadOnlyList<SrvRecord> SubmissionSrv,
        IReadOnlyList<SrvRecord> AutodiscoverSrv,
        IReadOnlyList<string> MxHosts);

    private sealed class DiscoveryRun(
        string localPart,
        string domain,
        string password,
        IProgress<AutodiscoverProgress>? progress)
    {
        public string LocalPart { get; } = localPart;
        public string Domain { get; } = domain;
        public string Password { get; } = password;
        public List<string> Steps { get; } = [];
        public HashSet<string> TriedPairs { get; } = new(StringComparer.OrdinalIgnoreCase);
        public AutodiscoverResult? AuthoritativeFailure { get; set; }
        public AutodiscoverResult? LiveTlsFailure { get; set; }
        public AutodiscoverResult? AutoconfigFailure { get; set; }

        public void Report(string stage, string message) =>
            progress?.Report(new AutodiscoverProgress(stage, message));
    }
}
