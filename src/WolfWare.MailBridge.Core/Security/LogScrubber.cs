using System.Text.RegularExpressions;

namespace WolfWare.MailBridge.Core.Security;

public static partial class LogScrubber
{
    public const string RedactedPlaceholder = "[REDACTED]";
    private const int RegexTimeoutMs = 500;
    private const int MaxScrubInputLength = 65_536;

    // Todos los patrones usan RegexOptions.NonBacktracking (tiempo lineal O(N) garantizado, sin backreferences ni lookarounds)
    [GeneratedRegex(
        @"-----BEGIN [A-Z0-9 ]*PRIVATE KEY-----[\s\S]*?-----END [A-Z0-9 ]*PRIVATE KEY-----",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        RegexTimeoutMs)]
    private static partial Regex PrivateKeyBlockRegex();

    [GeneratedRegex(
        @"(?<prefix>[""']?\b(?:password|passwd|pwd|pass|secret|token|api[_-]?key|access[_-]?token|refresh[_-]?token|client[_-]?secret|authorization)\b[""']?\s*[:=]\s*)(?:""(?<dq>(?:\\.|[^""\\\r\n])*)""|'(?<sq>(?:\\.|[^'\\\r\n])*)'|(?<val>[^""'\s,;}\r\n]+))",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        RegexTimeoutMs)]
    private static partial Regex SensitiveKeyValueRegex();

    [GeneratedRegex(
        @"(?<prefix>\b(?:Bearer|Basic)\s+)(?<value>[A-Za-z0-9\-._~+/=]{8,})",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        RegexTimeoutMs)]
    private static partial Regex AuthHeaderTokenRegex();

    [GeneratedRegex(
        @"(?<prefix>\b[a-z][a-z0-9+.\-]*://[^/\s:@]+:)(?<value>[^/\s@]+)(?<suffix>@)",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        RegexTimeoutMs)]
    private static partial Regex UrlEmbeddedPasswordRegex();

    [GeneratedRegex(
        @"(?<prefix>\bLOGIN\s+(?:""(?:\\.|[^""\\\r\n])*""|\S+)\s+)(?<value>""(?:\\.|[^""\\\r\n])*""|\S+)",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        RegexTimeoutMs)]
    private static partial Regex ImapLoginRegex();

    [GeneratedRegex(
        @"(?<prefix>\b(?:AUTHENTICATE|AUTH)\s+(?:PLAIN|LOGIN|XOAUTH2|OAUTHBEARER|CRAM-MD5|DIGEST-MD5|SCRAM-SHA-(?:1|256|512)(?:-PLUS)?|EXTERNAL)\s+)(?<value>[A-Za-z0-9\-._+/=]{6,})",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        RegexTimeoutMs)]
    private static partial Regex SaslAuthPayloadRegex();

    [GeneratedRegex(
        @"\bwwmb_(?:(?:u|at|rt)_)?[A-Za-z0-9\-_]{16,}\b",
        RegexOptions.NonBacktracking,
        RegexTimeoutMs)]
    private static partial Regex WebMcpTokenRegex();

    public static string Scrub(string? input, params ReadOnlySpan<string?> knownSecrets)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        string result = input.Length > MaxScrubInputLength
            ? input[..MaxScrubInputLength]
            : input;

        foreach (string? secret in knownSecrets)
        {
            if (!string.IsNullOrEmpty(secret) && secret.Length >= 3)
            {
                result = result.Replace(secret, RedactedPlaceholder, StringComparison.Ordinal);
            }
        }

        try
        {
            result = PrivateKeyBlockRegex().Replace(result, RedactedPlaceholder);
            result = UrlEmbeddedPasswordRegex().Replace(result, $"${{prefix}}{RedactedPlaceholder}${{suffix}}");
            result = AuthHeaderTokenRegex().Replace(result, $"${{prefix}}{RedactedPlaceholder}");
            result = WebMcpTokenRegex().Replace(result, RedactedPlaceholder);
            result = ImapLoginRegex().Replace(result, $"${{prefix}}{RedactedPlaceholder}");
            result = SaslAuthPayloadRegex().Replace(result, $"${{prefix}}{RedactedPlaceholder}");
            result = SensitiveKeyValueRegex().Replace(result, ReplaceSensitiveKeyValue);
            return result;
        }
        catch (RegexMatchTimeoutException)
        {
            return RedactedPlaceholder;
        }
    }

    private static string ReplaceSensitiveKeyValue(Match match)
    {
        string prefix = match.Groups["prefix"].Value;
        if (match.Groups["dq"].Success)
        {
            return $"{prefix}\"{RedactedPlaceholder}\"";
        }

        if (match.Groups["sq"].Success)
        {
            return $"{prefix}'{RedactedPlaceholder}'";
        }

        return $"{prefix}{RedactedPlaceholder}";
    }
}
