using System.Net;
using System.Text;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Autodiscover;
using WolfWare.MailBridge.Core.Localization;
using Xunit;
using SrvRecord = WolfWare.MailBridge.Core.Autodiscover.SrvRecord;

namespace WolfWare.MailBridge.Tests;

public sealed class AutodiscoverTests
{
    [Fact]
    public async Task DiscoverAndVerify_UsesDnsSrvFirstAndDetectsWebmail()
    {
        FakeDnsClient dns = new();
        dns.Srv["_imaps._tcp.example.org"] = [new SrvRecord("imap.example.org", 993, 10, 1)];
        dns.Srv["_submissions._tcp.example.org"] = [new SrvRecord("smtp.example.org", 465, 10, 1)];

        FakeHttpClient http = new();
        http.WebmailUrls.Add("https://webmail.example.org/");

        FakeProbe probe = new() { AcceptedUsername = "ana@example.org" };

        MailAutodiscoverService service = new(dns, http, probe);
        AutodiscoverResult result = await service.DiscoverAndVerifyAsync(
            new AutodiscoverRequest("ana@example.org", "ClaveDemo123"),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.True(result.CredentialsVerified);
        Assert.Equal(AppLocalization.Get("Discover_SourceDnsSrv"), result.DiscoverySource);
        Assert.Equal("imap.example.org", result.Imap?.Host);
        Assert.Equal(993, result.Imap?.Port);
        Assert.Equal(MailSecurityMode.SslTls, result.Imap?.Security);
        Assert.Equal("smtp.example.org", result.Smtp?.Host);
        Assert.Equal(465, result.Smtp?.Port);
        Assert.Equal("https://webmail.example.org/", result.WebmailUrl);
    }

    [Fact]
    public async Task DiscoverAndVerify_UsesOutlookAutodiscoverSrvOverStaleWellKnownAutoconfig()
    {
        const string outlookXml = """
            <?xml version="1.0"?>
            <Autodiscover xmlns="http://schemas.microsoft.com/exchange/autodiscover/responseschema/2006">
              <Response xmlns="http://schemas.microsoft.com/exchange/autodiscover/outlook/responseschema/2006a">
                <Account>
                  <AccountType>email</AccountType>
                  <Action>settings</Action>
                  <Protocol>
                    <Type>IMAP</Type>
                    <Server>mail.example.org</Server>
                    <Port>993</Port>
                    <LoginName>ana@example.org</LoginName>
                    <SSL>on</SSL>
                  </Protocol>
                  <Protocol>
                    <Type>SMTP</Type>
                    <Server>mail.example.org</Server>
                    <Port>465</Port>
                    <LoginName>ana@example.org</LoginName>
                    <SSL>on</SSL>
                  </Protocol>
                </Account>
              </Response>
            </Autodiscover>
            """;

        const string staleAutoconfigXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <clientConfig version="1.1">
              <emailProvider id="old.hosting.example">
                <incomingServer type="imap">
                  <hostname>old.hosting.example</hostname>
                  <port>993</port>
                  <socketType>SSL</socketType>
                  <username>%EMAILADDRESS%</username>
                </incomingServer>
                <outgoingServer type="smtp">
                  <hostname>old.hosting.example</hostname>
                  <port>465</port>
                  <socketType>SSL</socketType>
                  <username>%EMAILADDRESS%</username>
                </outgoingServer>
              </emailProvider>
            </clientConfig>
            """;

        FakeDnsClient dns = new();
        dns.Srv["_autodiscover._tcp.example.org"] = [new SrvRecord("srv01.hosting.example", 443, 0, 0)];
        dns.Mx["example.org"] = ["srv01.hosting.example"];

        FakeHttpClient http = new();
        http.PostXmlByUrl["https://srv01.hosting.example/autodiscover/autodiscover.xml"] = outlookXml;
        http.XmlByHost["example.org"] = staleAutoconfigXml;

        FakeProbe probe = new()
        {
            AcceptedUsername = "ana@example.org",
            AcceptedImapHost = "mail.example.org",
            AcceptedSmtpHost = "mail.example.org",
        };

        MailAutodiscoverService service = new(dns, http, probe);
        AutodiscoverResult result = await service.DiscoverAndVerifyAsync(
            new AutodiscoverRequest("ana@example.org", "ClaveDemo123"),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(AppLocalization.Get("Discover_SourceOutlookAutodiscover"), result.DiscoverySource);
        Assert.Equal("mail.example.org", result.Imap?.Host);
        Assert.Equal(993, result.Imap?.Port);
        Assert.Equal(MailSecurityMode.SslTls, result.Imap?.Security);
        Assert.Equal("mail.example.org", result.Smtp?.Host);
        Assert.Equal(465, result.Smtp?.Port);
        Assert.Equal(MailSecurityMode.SslTls, result.Smtp?.Security);
    }

    [Fact]
    public async Task DiscoverAndVerify_FollowsOutlookHttpRedirectAndRedirectUrlActionSafely()
    {
        const string redirectXml = """
            <?xml version="1.0" encoding="utf-8"?>
            <Autodiscover xmlns="http://schemas.microsoft.com/exchange/autodiscover/responseschema/2006">
              <Response xmlns="http://schemas.microsoft.com/exchange/autodiscover/outlook/responseschema/2006a">
                <Account>
                  <AccountType>email</AccountType>
                  <Action>redirectUrl</Action>
                  <RedirectUrl>https://autodiscover-final.hosting.example/autodiscover/autodiscover.xml</RedirectUrl>
                </Account>
              </Response>
            </Autodiscover>
            """;

        const string finalXml = """
            <?xml version="1.0" encoding="utf-8"?>
            <Autodiscover xmlns="http://schemas.microsoft.com/exchange/autodiscover/responseschema/2006">
              <Response xmlns="http://schemas.microsoft.com/exchange/autodiscover/outlook/responseschema/2006a">
                <Account>
                  <AccountType>email</AccountType>
                  <Action>settings</Action>
                  <Protocol>
                    <Type>IMAP</Type>
                    <Server>imap.hosting.example</Server>
                    <Port>993</Port>
                    <Encryption>SSL</Encryption>
                    <LoginName>maria@example.net</LoginName>
                  </Protocol>
                  <Protocol>
                    <Type>SMTP</Type>
                    <Server>smtp.hosting.example</Server>
                    <Port>587</Port>
                    <Encryption>TLS</Encryption>
                    <LoginName>maria@example.net</LoginName>
                  </Protocol>
                </Account>
              </Response>
            </Autodiscover>
            """;

        FakeDnsClient dns = new();
        FakeHttpClient http = new();
        http.HttpRedirects["http://autodiscover.example.net/autodiscover/autodiscover.xml"] =
            new Uri("https://autodiscover-hop.hosting.example/autodiscover/autodiscover.xml");
        http.PostXmlByUrl["https://autodiscover-hop.hosting.example/autodiscover/autodiscover.xml"] = redirectXml;
        http.PostXmlByUrl["https://autodiscover-final.hosting.example/autodiscover/autodiscover.xml"] = finalXml;

        FakeProbe probe = new() { AcceptedUsername = "maria@example.net" };

        MailAutodiscoverService service = new(dns, http, probe);
        AutodiscoverResult result = await service.DiscoverAndVerifyAsync(
            new AutodiscoverRequest("maria@example.net", "ClaveDemo456"),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal("imap.hosting.example", result.Imap?.Host);
        Assert.Equal(993, result.Imap?.Port);
        Assert.Equal(MailSecurityMode.SslTls, result.Imap?.Security);
        Assert.Equal("smtp.hosting.example", result.Smtp?.Host);
        Assert.Equal(587, result.Smtp?.Port);
        Assert.Equal(MailSecurityMode.StartTls, result.Smtp?.Security);
    }

    [Fact]
    public async Task DiscoverAndVerify_CascadesPastStaleAutoconfigXmlToLiveTlsProbeWithCname()
    {
        const string staleXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <clientConfig version="1.1">
              <emailProvider id="decommissioned.hosting.example">
                <incomingServer type="imap">
                  <hostname>decommissioned.hosting.example</hostname>
                  <port>993</port>
                  <socketType>SSL</socketType>
                  <username>%EMAILADDRESS%</username>
                </incomingServer>
                <outgoingServer type="smtp">
                  <hostname>decommissioned.hosting.example</hostname>
                  <port>465</port>
                  <socketType>SSL</socketType>
                  <username>%EMAILADDRESS%</username>
                </outgoingServer>
              </emailProvider>
            </clientConfig>
            """;

        FakeDnsClient dns = new();
        dns.Cname["mail.example.com"] = "live02.hosting.example";
        dns.Mx["example.com"] = ["live02.hosting.example"];

        FakeHttpClient http = new();
        http.XmlByHost["example.com"] = staleXml;

        FakeProbe probe = new()
        {
            AcceptedUsername = "ventas@example.com",
            AcceptedImapHost = "live02.hosting.example",
            AcceptedSmtpHost = "live02.hosting.example",
            ReachableImap = { ("live02.hosting.example", 993, MailSecurityMode.SslTls) },
            ReachableSmtp = { ("live02.hosting.example", 465, MailSecurityMode.SslTls) },
        };

        MailAutodiscoverService service = new(dns, http, probe);
        AutodiscoverResult result = await service.DiscoverAndVerifyAsync(
            new AutodiscoverRequest("ventas@example.com", "ClaveDemo789"),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(AppLocalization.Get("Discover_SourceTlsProbe"), result.DiscoverySource);
        Assert.Equal("live02.hosting.example", result.Imap?.Host);
        Assert.Equal("live02.hosting.example", result.Smtp?.Host);
    }

    [Fact]
    public async Task DiscoverAndVerify_AutoHealsSplitPortFailureBetweenSslAndStartTls()
    {
        FakeDnsClient dns = new();
        dns.Srv["_imaps._tcp.example.org"] = [new SrvRecord("mail.example.org", 993, 10, 1)];
        dns.Srv["_submissions._tcp.example.org"] = [new SrvRecord("mail.example.org", 465, 10, 1)];

        FakeProbe probe = new()
        {
            AcceptedUsername = "soporte@example.org",
            AcceptedImapEndpoint = new ServerEndpoint("mail.example.org", 993, MailSecurityMode.SslTls),
            AcceptedSmtpEndpoint = new ServerEndpoint("mail.example.org", 587, MailSecurityMode.StartTls),
        };

        MailAutodiscoverService service = new(dns, new FakeHttpClient(), probe);
        AutodiscoverResult result = await service.DiscoverAndVerifyAsync(
            new AutodiscoverRequest("soporte@example.org", "ClaveDemo321"),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(993, result.Imap?.Port);
        Assert.Equal(MailSecurityMode.SslTls, result.Imap?.Security);
        Assert.Equal(587, result.Smtp?.Port);
        Assert.Equal(MailSecurityMode.StartTls, result.Smtp?.Security);
    }

    [Fact]
    public async Task DiscoverAndVerify_QueriesIspdbByMxRootDomainWhenEnabled()
    {
        const string providerXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <clientConfig version="1.1">
              <emailProvider id="cloudmail.example">
                <incomingServer type="imap">
                  <hostname>imap.cloudmail.example</hostname>
                  <port>993</port>
                  <socketType>SSL</socketType>
                  <username>%EMAILADDRESS%</username>
                </incomingServer>
                <outgoingServer type="smtp">
                  <hostname>smtp.cloudmail.example</hostname>
                  <port>587</port>
                  <socketType>STARTTLS</socketType>
                  <username>%EMAILADDRESS%</username>
                </outgoingServer>
              </emailProvider>
            </clientConfig>
            """;

        FakeDnsClient dns = new();
        dns.Mx["corp.example"] = ["mx01.cloudmail.example"];

        FakeHttpClient http = new();
        http.XmlByUrl["https://autoconfig.thunderbird.net/v1.1/cloudmail.example"] = providerXml;

        FakeProbe probe = new() { AcceptedUsername = "info@corp.example" };

        MailAutodiscoverService service = new(dns, http, probe);
        AutodiscoverResult result = await service.DiscoverAndVerifyAsync(
            new AutodiscoverRequest("info@corp.example", "ClaveDemo999", UseIspdbFallback: true),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal("imap.cloudmail.example", result.Imap?.Host);
        Assert.Equal("smtp.cloudmail.example", result.Smtp?.Host);
        Assert.Equal(587, result.Smtp?.Port);
    }

    [Fact]
    public async Task DiscoverAndVerify_UsesMozillaAutoconfigXmlAndResolvesLocalPartFallback()
    {
        const string autoconfigXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <clientConfig version="1.1">
              <emailProvider id="example.net">
                <incomingServer type="imap">
                  <hostname>imap.example.net</hostname>
                  <port>143</port>
                  <socketType>STARTTLS</socketType>
                  <username>%EMAILLOCALPART%</username>
                </incomingServer>
                <incomingServer type="imap">
                  <hostname>imap.example.net</hostname>
                  <port>993</port>
                  <socketType>SSL</socketType>
                  <username>%EMAILLOCALPART%</username>
                </incomingServer>
                <outgoingServer type="smtp">
                  <hostname>smtp.example.net</hostname>
                  <port>587</port>
                  <socketType>STARTTLS</socketType>
                  <username>%EMAILLOCALPART%</username>
                </outgoingServer>
              </emailProvider>
              <webMail>
                <loginPage url="https://correo.example.net/login" />
              </webMail>
            </clientConfig>
            """;

        FakeDnsClient dns = new();
        FakeHttpClient http = new();
        http.XmlByHost["autoconfig.example.net"] = autoconfigXml;

        FakeProbe probe = new() { AcceptedUsername = "luis" };

        MailAutodiscoverService service = new(dns, http, probe);
        AutodiscoverResult result = await service.DiscoverAndVerifyAsync(
            new AutodiscoverRequest("luis@example.net", "ClaveDemo456"),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(AppLocalization.Get("Discover_SourceAutoconfig"), result.DiscoverySource);
        Assert.Equal(993, result.Imap?.Port);
        Assert.Equal(MailSecurityMode.SslTls, result.Imap?.Security);
        Assert.Equal(587, result.Smtp?.Port);
        Assert.Equal(MailSecurityMode.StartTls, result.Smtp?.Security);
        Assert.Equal("luis", result.Username);
        Assert.Equal("https://correo.example.net/login", result.WebmailUrl);
    }

    [Fact]
    public void AutoconfigAndOutlookParsers_RejectXxeUnencryptedAndPrivateHostsFailClosed()
    {
        const string xxeXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE foo [<!ENTITY xxe SYSTEM "file:///C:/Windows/win.ini">]>
            <clientConfig version="1.1">
              <emailProvider id="example.org">
                <incomingServer type="imap">
                  <hostname>&xxe;</hostname>
                  <port>993</port>
                  <socketType>SSL</socketType>
                </incomingServer>
              </emailProvider>
            </clientConfig>
            """;

        Assert.Null(AutoconfigXmlParser.Parse(xxeXml, "usuario@example.org"));

        const string plainOnlyXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <clientConfig version="1.1">
              <emailProvider id="example.org">
                <incomingServer type="imap">
                  <hostname>imap.example.org</hostname>
                  <port>143</port>
                  <socketType>plain</socketType>
                </incomingServer>
              </emailProvider>
            </clientConfig>
            """;

        Assert.Null(AutoconfigXmlParser.Parse(plainOnlyXml, "usuario@example.org"));

        const string outlookXxe = """
            <?xml version="1.0"?>
            <!DOCTYPE foo [<!ENTITY xxe SYSTEM "file:///C:/Windows/win.ini">]>
            <Autodiscover><Response><Account><Action>settings</Action><Protocol><Type>IMAP</Type><Server>&xxe;</Server><Port>993</Port><SSL>on</SSL></Protocol></Account></Response></Autodiscover>
            """;

        Assert.Null(OutlookAutodiscoverXmlParser.Parse(outlookXxe, "usuario@example.org"));

        const string outlookUnencrypted = """
            <?xml version="1.0"?>
            <Autodiscover>
              <Response>
                <Account>
                  <Action>settings</Action>
                  <Protocol><Type>IMAP</Type><Server>imap.example.org</Server><Port>143</Port><Encryption>None</Encryption></Protocol>
                  <Protocol><Type>SMTP</Type><Server>127.0.0.1</Server><Port>465</Port><SSL>on</SSL></Protocol>
                </Account>
              </Response>
            </Autodiscover>
            """;

        Assert.Null(OutlookAutodiscoverXmlParser.Parse(outlookUnencrypted, "usuario@example.org"));

        const string outlookPrivateRedirect = """
            <?xml version="1.0"?>
            <Autodiscover><Response><Account><Action>redirectUrl</Action><RedirectUrl>https://127.0.0.1/autodiscover/autodiscover.xml</RedirectUrl></Account></Response></Autodiscover>
            """;

        Assert.Null(OutlookAutodiscoverXmlParser.Parse(outlookPrivateRedirect, "usuario@example.org"));

        const string outlookPort587SslOn = """
            <?xml version="1.0"?>
            <Autodiscover>
              <Response>
                <Account>
                  <Action>settings</Action>
                  <Protocol><Type>SMTP</Type><Server>smtp.example.org</Server><Port>587</Port><SSL>on</SSL></Protocol>
                </Account>
              </Response>
            </Autodiscover>
            """;

        ParsedOutlookAutodiscover? parsed587 = OutlookAutodiscoverXmlParser.Parse(outlookPort587SslOn, "usuario@example.org");
        Assert.NotNull(parsed587);
        Assert.Equal(587, parsed587!.Smtp?.Port);
        Assert.Equal(MailSecurityMode.StartTls, parsed587.Smtp?.Security);
    }

    [Fact]
    public async Task DiscoverAndVerify_FallsBackToSmartTlsProbingIncludingMxHost()
    {
        FakeDnsClient dns = new();
        dns.Mx["example.invalid"] = ["mx1.mailhost.invalid"];

        FakeHttpClient http = new();
        FakeProbe probe = new()
        {
            AcceptedUsername = "info@example.invalid",
            ReachableImap = { ("mail.example.invalid", 993, MailSecurityMode.SslTls) },
            ReachableSmtp = { ("mx1.mailhost.invalid", 587, MailSecurityMode.StartTls) },
        };

        MailAutodiscoverService service = new(dns, http, probe);
        AutodiscoverResult result = await service.DiscoverAndVerifyAsync(
            new AutodiscoverRequest("info@example.invalid", "ClaveDemo789"),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(AppLocalization.Get("Discover_SourceTlsProbe"), result.DiscoverySource);
        Assert.Equal("mail.example.invalid", result.Imap?.Host);
        Assert.Equal(993, result.Imap?.Port);
        Assert.Equal("mx1.mailhost.invalid", result.Smtp?.Host);
        Assert.Equal(587, result.Smtp?.Port);
    }

    [Fact]
    public async Task DiscoverAndVerify_ReturnsHumanMessageWhenServersNotFound()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        MailAutodiscoverService service = new(new FakeDnsClient(), new FakeHttpClient(), new FakeProbe());

        AutodiscoverResult invalidEmail = await service.DiscoverAndVerifyAsync(new AutodiscoverRequest("no-es-correo", "abc"), cancellationToken: ct);
        Assert.False(invalidEmail.Succeeded);
        Assert.Equal(AppLocalization.Get("Discover_InvalidEmail"), invalidEmail.Message);

        AutodiscoverResult malformedDomain = await service.DiscoverAndVerifyAsync(new AutodiscoverRequest("test@bad:host.com", "abc"), cancellationToken: ct);
        Assert.False(malformedDomain.Succeeded);
        Assert.Equal(AppLocalization.Get("Discover_InvalidEmail"), malformedDomain.Message);
        Assert.False(MailAutodiscoverService.TrySplitEmail("test@[::1]", out _, out _, out _));

        AutodiscoverResult notFound = await service.DiscoverAndVerifyAsync(new AutodiscoverRequest("nadie@unknown.invalid", "abc"), cancellationToken: ct);
        Assert.False(notFound.Succeeded);
        Assert.Equal(AppLocalization.Get("Discover_NotFoundManual"), notFound.Message);
    }

    [Fact]
    public async Task AutoconfigAndDns_RejectPrivateLoopbackAndReservedHostsFailClosed()
    {
        const string privateHostXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <clientConfig version="1.1">
              <emailProvider id="example.org">
                <incomingServer type="imap">
                  <hostname>127.0.0.1</hostname>
                  <port>993</port>
                  <socketType>SSL</socketType>
                </incomingServer>
                <outgoingServer type="smtp">
                  <hostname>localhost.</hostname>
                  <port>465</port>
                  <socketType>SSL</socketType>
                </outgoingServer>
              </emailProvider>
            </clientConfig>
            """;

        Assert.Null(AutoconfigXmlParser.Parse(privateHostXml, "user@example.org"));

        FakeDnsClient dns = new();
        dns.Srv["_imaps._tcp.example.org"] = [new SrvRecord("127.0.0.1", 993, 10, 1)];
        dns.Srv["_submissions._tcp.example.org"] = [new SrvRecord("localhost.", 465, 10, 1)];
        dns.Srv["_autodiscover._tcp.example.org"] = [new SrvRecord("169.254.169.254", 443, 0, 0)];
        dns.Mx["example.org"] = ["169.254.169.254", "intranet.local."];

        FakeProbe probe = new() { AcceptedUsername = "user@example.org" };
        MailAutodiscoverService service = new(dns, new FakeHttpClient(), probe);
        AutodiscoverResult result = await service.DiscoverAndVerifyAsync(
            new AutodiscoverRequest("user@example.org", "Clave123"),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task HttpAutoconfigClient_BlocksDowngradePrivateRedirectAndAllowsSafeHttpsUpgrade()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using StubHttpMessageHandler handler = new(request =>
        {
            string url = request.RequestUri!.AbsoluteUri;
            if (url.Contains("downgrade", StringComparison.Ordinal))
            {
                HttpResponseMessage redirect = new(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri("http://autoconfig.example.org/mail/config-v1.1.xml");
                return redirect;
            }

            if (url.Contains("ssrf", StringComparison.Ordinal))
            {
                HttpResponseMessage redirect = new(HttpStatusCode.MovedPermanently);
                redirect.Headers.Location = new Uri("https://127.0.0.1/secret");
                return redirect;
            }

            if (url.Contains("oversized", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(new byte[300_000]),
                };
            }

            if (url.Contains("http-upgrade-ok", StringComparison.Ordinal))
            {
                HttpResponseMessage redirect = new(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri("https://mail.hosting.example/autodiscover/autodiscover.xml");
                return redirect;
            }

            if (url.Contains("pox-ok", StringComparison.Ordinal) && request.Method == HttpMethod.Post)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("<Autodiscover/>", Encoding.UTF8, "text/xml"),
                };
            }

            if (url.Contains("webmail-fallback", StringComparison.Ordinal))
            {
                return request.Method == HttpMethod.Head
                    ? new HttpResponseMessage(HttpStatusCode.MethodNotAllowed)
                    : new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        RequestMessage = request,
                        Content = new StringContent("ok", Encoding.UTF8),
                    };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using HttpClient httpClient = new(handler);
        using HttpAutoconfigClient client = new(httpClient);

        Assert.Null(await client.GetXmlAsync(new Uri("https://downgrade.example.org/config.xml"), ct));
        Assert.Null(await client.GetXmlAsync(new Uri("https://ssrf.example.org/config.xml"), ct));
        Assert.Null(await client.GetXmlAsync(new Uri("https://oversized.example.org/config.xml"), ct));
        Assert.Null(await client.PostXmlAsync(new Uri("https://ssrf.example.org/autodiscover.xml"), "<Autodiscover/>", ct));
        Assert.Equal("<Autodiscover/>", await client.PostXmlAsync(new Uri("https://pox-ok.example.org/autodiscover.xml"), "<Autodiscover/>", ct));

        Assert.Equal(
            "https://mail.hosting.example/autodiscover/autodiscover.xml",
            (await client.ResolveHttpsRedirectAsync(new Uri("http://http-upgrade-ok.example.org/autodiscover/autodiscover.xml"), ct))?.AbsoluteUri);
        Assert.Null(await client.ResolveHttpsRedirectAsync(new Uri("http://downgrade.example.org/autodiscover/autodiscover.xml"), ct));
        Assert.Null(await client.ResolveHttpsRedirectAsync(new Uri("http://ssrf.example.org/autodiscover/autodiscover.xml"), ct));

        Uri? webmail = await client.ProbeWebmailAsync(new Uri("https://webmail-fallback.example.org/"), ct);
        Assert.Equal("https://webmail-fallback.example.org/", webmail?.AbsoluteUri);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private sealed class FakeDnsClient : IDnsLookupClient
    {
        public Dictionary<string, IReadOnlyList<SrvRecord>> Srv { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, IReadOnlyList<string>> Mx { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> Cname { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<IReadOnlyList<SrvRecord>> QuerySrvAsync(string query, CancellationToken cancellationToken = default) =>
            Task.FromResult(Srv.TryGetValue(query, out IReadOnlyList<SrvRecord>? records) ? records : []);

        public Task<IReadOnlyList<string>> QueryMxAsync(string domain, CancellationToken cancellationToken = default) =>
            Task.FromResult(Mx.TryGetValue(domain, out IReadOnlyList<string>? hosts) ? hosts : []);

        public Task<string?> QueryCnameAsync(string host, CancellationToken cancellationToken = default) =>
            Task.FromResult(Cname.TryGetValue(host, out string? target) ? target : null);
    }

    private sealed class FakeHttpClient : IAutoconfigHttpClient
    {
        public Dictionary<string, string> XmlByHost { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> XmlByUrl { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> PostXmlByUrl { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, Uri> HttpRedirects { get; } = new(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> WebmailUrls { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<string?> GetXmlAsync(Uri url, CancellationToken cancellationToken = default)
        {
            if (XmlByUrl.TryGetValue(url.AbsoluteUri, out string? byUrl))
            {
                return Task.FromResult<string?>(byUrl);
            }

            return Task.FromResult(XmlByHost.TryGetValue(url.Host, out string? xml) ? xml : null);
        }

        public Task<string?> PostXmlAsync(Uri url, string xmlBody, CancellationToken cancellationToken = default) =>
            Task.FromResult(PostXmlByUrl.TryGetValue(url.AbsoluteUri, out string? xml) ? xml : null);

        public Task<Uri?> ResolveHttpsRedirectAsync(Uri httpUrl, CancellationToken cancellationToken = default) =>
            Task.FromResult(HttpRedirects.TryGetValue(httpUrl.AbsoluteUri, out Uri? target) ? target : null);

        public Task<Uri?> ProbeWebmailAsync(Uri url, CancellationToken cancellationToken = default) =>
            Task.FromResult(WebmailUrls.Contains(url.AbsoluteUri) ? url : null);
    }

    private sealed class FakeProbe : IMailConnectionProbe
    {
        public string? AcceptedUsername { get; init; }

        public string? AcceptedImapHost { get; init; }

        public string? AcceptedSmtpHost { get; init; }

        public ServerEndpoint? AcceptedImapEndpoint { get; init; }

        public ServerEndpoint? AcceptedSmtpEndpoint { get; init; }

        public HashSet<(string Host, int Port, MailSecurityMode Mode)> ReachableImap { get; } = [];

        public HashSet<(string Host, int Port, MailSecurityMode Mode)> ReachableSmtp { get; } = [];

        public Task<bool> ProbeImapEndpointAsync(ServerEndpoint endpoint, CancellationToken cancellationToken = default) =>
            Task.FromResult(ReachableImap.Contains((endpoint.Host, endpoint.Port, endpoint.Security)));

        public Task<bool> ProbeSmtpEndpointAsync(ServerEndpoint endpoint, CancellationToken cancellationToken = default) =>
            Task.FromResult(ReachableSmtp.Contains((endpoint.Host, endpoint.Port, endpoint.Security)));

        public Task<ConnectionTestResult> TestCredentialsAsync(
            ServerEndpoint imap,
            ServerEndpoint smtp,
            string username,
            string password,
            CancellationToken cancellationToken = default)
        {
            bool userOk = string.Equals(username, AcceptedUsername, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(password);
            bool imapOk = userOk
                && (AcceptedImapHost is null || string.Equals(imap.Host, AcceptedImapHost, StringComparison.OrdinalIgnoreCase))
                && (AcceptedImapEndpoint is null || imap == AcceptedImapEndpoint);
            bool smtpOk = userOk
                && (AcceptedSmtpHost is null || string.Equals(smtp.Host, AcceptedSmtpHost, StringComparison.OrdinalIgnoreCase))
                && (AcceptedSmtpEndpoint is null || smtp == AcceptedSmtpEndpoint);
            bool ok = imapOk && smtpOk;

            return Task.FromResult(new ConnectionTestResult(
                Succeeded: ok,
                ImapSucceeded: imapOk,
                SmtpSucceeded: smtpOk,
                Message: ok ? "OK" : "Usuario o contraseña incorrectos."));
        }
    }
}
