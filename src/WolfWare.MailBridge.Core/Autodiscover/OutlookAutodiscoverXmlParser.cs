using System.Xml;
using System.Xml.Linq;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Autodiscover;

public static class OutlookAutodiscoverXmlParser
{
    private const long MaxDocumentCharacters = 262_144;
    private const string RequestNamespace = "http://schemas.microsoft.com/exchange/autodiscover/outlook/requestschema/2006";
    private const string ResponseSchema = "http://schemas.microsoft.com/exchange/autodiscover/outlook/responseschema/2006a";

    public static string BuildRequestXml(string emailAddress)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(emailAddress);
        XNamespace ns = RequestNamespace;
        XDocument doc = new(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(
                ns + "Autodiscover",
                new XElement(
                    ns + "Request",
                    new XElement(ns + "EMailAddress", emailAddress.Trim()),
                    new XElement(ns + "AcceptableResponseSchema", ResponseSchema))));
        return doc.Declaration + Environment.NewLine + doc.Root;
    }

    public static ParsedOutlookAutodiscover? Parse(string xmlContent, string emailAddress)
    {
        if (string.IsNullOrWhiteSpace(xmlContent) || string.IsNullOrWhiteSpace(emailAddress))
        {
            return null;
        }

        if (!MailAutodiscoverService.TrySplitEmail(emailAddress, out string email, out string localPart, out string domain))
        {
            return null;
        }

        XmlReaderSettings settings = new()
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxDocumentCharacters,
            MaxCharactersFromEntities = 1024,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
        };

        XDocument document;
        try
        {
            using StringReader stringReader = new(xmlContent);
            using XmlReader reader = XmlReader.Create(stringReader, settings);
            document = XDocument.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }

        XElement? account = document.Root?
            .Descendants()
            .FirstOrDefault(e => string.Equals(e.Name.LocalName, "Account", StringComparison.OrdinalIgnoreCase));
        if (account is null)
        {
            return null;
        }

        string? action = GetChildValue(account, "Action");
        if (string.Equals(action, "redirectUrl", StringComparison.OrdinalIgnoreCase))
        {
            string? rawRedirectUrl = GetChildValue(account, "RedirectUrl");
            if (string.IsNullOrWhiteSpace(rawRedirectUrl))
            {
                return null;
            }

            WebmailUrlValidationResult urlCheck = WebmailUrlValidator.Validate(rawRedirectUrl, allowPrivateHosts: false);
            return urlCheck.IsValid && urlCheck.NormalizedUri is not null
                ? new ParsedOutlookAutodiscover(null, null, null, urlCheck.NormalizedUri, null)
                : null;
        }

        if (string.Equals(action, "redirectAddr", StringComparison.OrdinalIgnoreCase))
        {
            string? rawRedirectAddr = GetChildValue(account, "RedirectAddr");
            return MailAutodiscoverService.TrySplitEmail(rawRedirectAddr, out string normalizedAddr, out _, out _)
                ? new ParsedOutlookAutodiscover(null, null, null, null, normalizedAddr)
                : null;
        }

        if (!string.IsNullOrWhiteSpace(action)
            && !string.Equals(action, "settings", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        (ServerEndpoint? imap, string? imapUser) = ExtractBestProtocol(account, "IMAP", isImap: true, email, localPart, domain);
        (ServerEndpoint? smtp, string? smtpUser) = ExtractBestProtocol(account, "SMTP", isImap: false, email, localPart, domain);

        if (imap is null && smtp is null)
        {
            return null;
        }

        return new ParsedOutlookAutodiscover(imap, smtp, imapUser ?? smtpUser, null, null);
    }

    private static (ServerEndpoint? Endpoint, string? Username) ExtractBestProtocol(
        XElement account,
        string expectedType,
        bool isImap,
        string email,
        string localPart,
        string domain)
    {
        List<(ServerEndpoint Endpoint, string? Username, int Rank)> candidates = [];

        foreach (XElement protocol in account.Elements().Where(e => string.Equals(e.Name.LocalName, "Protocol", StringComparison.OrdinalIgnoreCase)))
        {
            string? type = GetChildValue(protocol, "Type");
            if (!string.Equals(type, expectedType, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? host = GetChildValue(protocol, "Server");
            if (string.IsNullOrWhiteSpace(host) || !WebmailUrlValidator.IsValidPublicMailHost(host))
            {
                continue;
            }

            string? portText = GetChildValue(protocol, "Port");
            string? encryption = GetChildValue(protocol, "Encryption");
            string? ssl = GetChildValue(protocol, "SSL");

            int? parsedPort = int.TryParse(portText, out int p) && p is >= 1 and <= 65535 ? p : null;
            (int Port, MailSecurityMode Security)? resolved = ResolvePortAndSecurity(parsedPort, encryption, ssl, isImap);
            if (resolved is null)
            {
                // Fail-closed: rechaza protocolos sin cifrado TLS/SSL en autodetección
                continue;
            }

            string? loginName = ResolveLoginName(GetChildValue(protocol, "LoginName"), email, localPart, domain);
            int rank = resolved.Value.Security == MailSecurityMode.SslTls ? 0 : 1;
            candidates.Add((new ServerEndpoint(host.Trim().TrimEnd('.'), resolved.Value.Port, resolved.Value.Security), loginName, rank));
        }

        if (candidates.Count == 0)
        {
            return (null, null);
        }

        (ServerEndpoint endpoint, string? username, _) = candidates.OrderBy(c => c.Rank).First();
        return (endpoint, username);
    }

    private static (int Port, MailSecurityMode Security)? ResolvePortAndSecurity(
        int? parsedPort,
        string? encryption,
        string? ssl,
        bool isImap)
    {
        int defaultSslPort = isImap ? 993 : 465;
        int defaultStartTlsPort = isImap ? 143 : 587;

        if (!string.IsNullOrWhiteSpace(encryption))
        {
            switch (encryption.Trim().ToUpperInvariant())
            {
                case "NONE":
                    return null;
                case "SSL":
                    return (parsedPort ?? defaultSslPort, MailSecurityMode.SslTls);
                case "TLS":
                    {
                        int port = parsedPort ?? defaultStartTlsPort;
                        MailSecurityMode mode = port == defaultSslPort ? MailSecurityMode.SslTls : MailSecurityMode.StartTls;
                        return (port, mode);
                    }
                case "AUTO":
                    {
                        int port = parsedPort ?? defaultSslPort;
                        MailSecurityMode mode = port == defaultStartTlsPort ? MailSecurityMode.StartTls : MailSecurityMode.SslTls;
                        return (port, mode);
                    }
                default:
                    return null;
            }
        }

        if (IsTruthy(ssl))
        {
            int port = parsedPort ?? defaultSslPort;
            MailSecurityMode mode = port == defaultStartTlsPort ? MailSecurityMode.StartTls : MailSecurityMode.SslTls;
            return (port, mode);
        }

        return null;
    }

    private static bool IsTruthy(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && value.Trim().ToUpperInvariant() is "ON" or "TRUE" or "1" or "YES";

    private static string? ResolveLoginName(string? rawLogin, string email, string localPart, string domain)
    {
        if (string.IsNullOrWhiteSpace(rawLogin))
        {
            return null;
        }

        return rawLogin.Trim()
            .Replace("%EMAILADDRESS%", email, StringComparison.OrdinalIgnoreCase)
            .Replace("%EMAILLOCALPART%", localPart, StringComparison.OrdinalIgnoreCase)
            .Replace("%EMAILDOMAIN%", domain, StringComparison.OrdinalIgnoreCase);
    }

    private static string? GetChildValue(XElement parent, string localName) =>
        parent.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase))?.Value?.Trim();
}
