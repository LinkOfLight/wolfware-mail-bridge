using System.Xml;
using System.Xml.Linq;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Autodiscover;

public static class AutoconfigXmlParser
{
    private const long MaxDocumentCharacters = 262_144;

    public static ParsedAutoconfig? Parse(string xmlContent, string emailAddress)
    {
        if (string.IsNullOrWhiteSpace(xmlContent) || string.IsNullOrWhiteSpace(emailAddress))
        {
            return null;
        }

        int atIndex = emailAddress.IndexOf('@', StringComparison.Ordinal);
        if (atIndex <= 0 || atIndex >= emailAddress.Length - 1)
        {
            return null;
        }

        string localPart = emailAddress[..atIndex];
        string domain = emailAddress[(atIndex + 1)..];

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

        XElement? emailProvider = document.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "emailProvider");
        if (emailProvider is null)
        {
            return null;
        }

        (ServerEndpoint? imap, string? imapUser) = ExtractBestServer(emailProvider, "incomingServer", "imap", emailAddress, localPart, domain);
        (ServerEndpoint? smtp, string? smtpUser) = ExtractBestServer(emailProvider, "outgoingServer", "smtp", emailAddress, localPart, domain);

        if (imap is null && smtp is null)
        {
            return null;
        }

        string? webmailUrl = ExtractWebmailUrl(document.Root);
        return new ParsedAutoconfig(imap, smtp, imapUser ?? smtpUser, webmailUrl);
    }

    private static (ServerEndpoint? Endpoint, string? Username) ExtractBestServer(
        XElement emailProvider,
        string elementName,
        string expectedType,
        string emailAddress,
        string localPart,
        string domain)
    {
        List<(ServerEndpoint Endpoint, string? Username, int Rank)> candidates = [];

        foreach (XElement server in emailProvider.Elements().Where(e => e.Name.LocalName == elementName))
        {
            string? type = server.Attribute("type")?.Value;
            if (!string.Equals(type, expectedType, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? host = GetChildValue(server, "hostname");
            string? portText = GetChildValue(server, "port");
            string? socketType = GetChildValue(server, "socketType");

            if (string.IsNullOrWhiteSpace(host)
                || !WebmailUrlValidator.IsValidPublicMailHost(host)
                || !int.TryParse(portText, out int port)
                || port is < 1 or > 65535)
            {
                continue;
            }

            MailSecurityMode? security = ParseSecurity(socketType);
            if (security is null)
            {
                // Fail-closed: rechaza servidores sin cifrado (plain) en autodetección
                continue;
            }

            string? usernameTemplate = GetChildValue(server, "username");
            string? resolvedUser = ResolveUsernameTemplate(usernameTemplate, emailAddress, localPart, domain);
            int rank = security == MailSecurityMode.SslTls ? 0 : 1;
            candidates.Add((new ServerEndpoint(host.Trim(), port, security.Value), resolvedUser, rank));
        }

        if (candidates.Count == 0)
        {
            return (null, null);
        }

        (ServerEndpoint endpoint, string? username, _) = candidates.OrderBy(c => c.Rank).First();
        return (endpoint, username);
    }

    private static MailSecurityMode? ParseSecurity(string? socketType)
    {
        if (string.IsNullOrWhiteSpace(socketType))
        {
            return null;
        }

        return socketType.Trim().ToUpperInvariant() switch
        {
            "SSL" or "TLS" => MailSecurityMode.SslTls,
            "STARTTLS" => MailSecurityMode.StartTls,
            _ => null,
        };
    }

    private static string? ResolveUsernameTemplate(string? template, string email, string localPart, string domain)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            return null;
        }

        return template.Trim()
            .Replace("%EMAILADDRESS%", email, StringComparison.OrdinalIgnoreCase)
            .Replace("%EMAILLOCALPART%", localPart, StringComparison.OrdinalIgnoreCase)
            .Replace("%EMAILDOMAIN%", domain, StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExtractWebmailUrl(XElement? root)
    {
        if (root is null)
        {
            return null;
        }

        XElement? webMail = root.Elements().FirstOrDefault(e => e.Name.LocalName == "webMail");
        XElement? loginPage = webMail?.Elements().FirstOrDefault(e => e.Name.LocalName == "loginPage");
        string? rawUrl = loginPage?.Attribute("url")?.Value;
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return null;
        }

        WebmailUrlValidationResult validation = WebmailUrlValidator.Validate(rawUrl, allowPrivateHosts: false);
        return validation.IsValid ? validation.NormalizedUri?.AbsoluteUri : null;
    }

    private static string? GetChildValue(XElement parent, string localName) =>
        parent.Elements().FirstOrDefault(e => e.Name.LocalName == localName)?.Value?.Trim();
}
