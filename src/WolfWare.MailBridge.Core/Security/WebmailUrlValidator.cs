using System.Net;
using System.Net.Sockets;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.Security;

public readonly record struct WebmailUrlValidationResult(bool IsValid, Uri? NormalizedUri, string? ErrorMessage)
{
    public static WebmailUrlValidationResult Valid(Uri uri) => new(true, uri, null);

    public static WebmailUrlValidationResult Invalid(string message) => new(false, null, message);
}

public static class WebmailUrlValidator
{
    public static WebmailUrlValidationResult Validate(
        string? rawUrl,
        bool allowPrivateHosts = false,
        AppLanguage? language = null)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return WebmailUrlValidationResult.Invalid(AppLocalization.Get("Webmail_Empty", language));
        }

        string trimmed = rawUrl.Trim();
        if (trimmed.Length > 2048 || trimmed.Any(char.IsControl))
        {
            return WebmailUrlValidationResult.Invalid(AppLocalization.Get("Webmail_InvalidChars", language));
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri))
        {
            return WebmailUrlValidationResult.Invalid(AppLocalization.Get("Webmail_InvalidFormat", language));
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return WebmailUrlValidationResult.Invalid(AppLocalization.Get("Webmail_HttpsRequired", language));
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return WebmailUrlValidationResult.Invalid(AppLocalization.Get("Webmail_NoCredentialsInUrl", language));
        }

        if (string.IsNullOrWhiteSpace(uri.Host) || uri.HostNameType == UriHostNameType.Unknown)
        {
            return WebmailUrlValidationResult.Invalid(AppLocalization.Get("Webmail_InvalidHost", language));
        }

        if (IsAlwaysBlockedHost(uri.Host))
        {
            return WebmailUrlValidationResult.Invalid(AppLocalization.Get("Webmail_PrivateHostBlocked", language));
        }

        if (!allowPrivateHosts && IsLoopbackOrPrivateHost(uri.Host))
        {
            return WebmailUrlValidationResult.Invalid(AppLocalization.Get("Webmail_PrivateHostBlocked", language));
        }

        return WebmailUrlValidationResult.Valid(uri);
    }

    public static bool IsValidPublicMailHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        string normalized = host.Trim().TrimEnd('.');
        if (normalized.Length == 0
            || normalized.Any(char.IsWhiteSpace)
            || normalized.Any(char.IsControl)
            || Uri.CheckHostName(normalized) != UriHostNameType.Dns)
        {
            return false;
        }

        return !IsLoopbackOrPrivateHost(normalized);
    }

    public static bool IsLoopbackOrPrivateHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return true;
        }

        string normalized = host.Trim().Trim('[', ']').TrimEnd('.');
        if (normalized.Length == 0)
        {
            return true;
        }

        if (normalized.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || normalized.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || normalized.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || normalized.EndsWith(".internal", StringComparison.OrdinalIgnoreCase)
            || normalized.EndsWith(".home.arpa", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!IPAddress.TryParse(normalized, out IPAddress? ip))
        {
            return false;
        }

        return IsPrivateOrReservedIp(ip);
    }

    public static bool IsAlwaysBlockedHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return true;
        }

        string normalized = host.Trim().Trim('[', ']').TrimEnd('.');
        if (!IPAddress.TryParse(normalized, out IPAddress? ip))
        {
            return false;
        }

        return IsAlwaysBlockedIp(ip);
    }

    public static bool IsAlwaysBlockedIp(IPAddress ip)
    {
        ArgumentNullException.ThrowIfNull(ip);

        if (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any))
        {
            return true;
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] b = ip.GetAddressBytes();
            return b[0] == 0
                || b[0] >= 224
                || (b[0] == 169 && b[1] == 254);
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return ip.IsIPv6LinkLocal || ip.IsIPv6Multicast;
        }

        return true;
    }

    public static bool IsPrivateOrReservedIp(IPAddress ip)
    {
        ArgumentNullException.ThrowIfNull(ip);

        if (IPAddress.IsLoopback(ip) || IsAlwaysBlockedIp(ip))
        {
            return true;
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] b = ip.GetAddressBytes();
            return b[0] == 10
                || b[0] == 127
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
                || (b[0] == 192 && b[1] == 0 && b[2] == 0)
                || (b[0] == 192 && b[1] == 0 && b[2] == 2)
                || (b[0] == 198 && (b[1] == 18 || b[1] == 19))
                || (b[0] == 198 && b[1] == 51 && b[2] == 100)
                || (b[0] == 203 && b[1] == 0 && b[2] == 113);
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            byte[] b = ip.GetAddressBytes();
            bool isIpv4Compatible = b[0] == 0 && b[1] == 0 && b[2] == 0 && b[3] == 0
                && b[4] == 0 && b[5] == 0 && b[6] == 0 && b[7] == 0
                && b[8] == 0 && b[9] == 0 && b[10] == 0 && b[11] == 0;
            bool isNat64WellKnown = b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xFF && b[3] == 0x9B
                && b[4] == 0 && b[5] == 0 && b[6] == 0 && b[7] == 0 && b[8] == 0 && b[9] == 0 && b[10] == 0 && b[11] == 0;
            bool isNat64LocalUse = b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xFF && b[3] == 0x9B
                && b[4] == 0x00 && b[5] == 0x01;
            bool isSixToFour = b[0] == 0x20 && b[1] == 0x02;
            bool isTeredo = b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x00 && b[3] == 0x00;
            bool isDiscard = b[0] == 0x01 && b[1] == 0x00
                && b[2] == 0 && b[3] == 0 && b[4] == 0 && b[5] == 0 && b[6] == 0 && b[7] == 0;
            bool isDocumentation = b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8;

            return ip.IsIPv6SiteLocal
                || (b[0] & 0xFE) == 0xFC
                || isIpv4Compatible
                || isNat64WellKnown
                || isNat64LocalUse
                || isSixToFour
                || isTeredo
                || isDiscard
                || isDocumentation;
        }

        return true;
    }
}
