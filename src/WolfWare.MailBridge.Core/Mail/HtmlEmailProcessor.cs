using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace WolfWare.MailBridge.Core.Mail;

// Escáner/tokenizer HTML lineal O(N) (cero backtracking ReDoS): extrae texto limpio descartando contenido oculto y sanitiza HTML saliente por lista blanca estricta.
internal static partial class HtmlEmailProcessor
{
    public const int MaxRawHtmlInputChars = 1_048_576;

    private static readonly HashSet<string> SkipSubtreeTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "head", "template", "noscript", "iframe", "object", "embed", "svg", "math",
    };

    private static readonly HashSet<string> OutgoingDropSubtreeTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "head", "template", "noscript", "iframe", "object", "embed", "form", "svg", "math",
    };

    private static readonly HashSet<string> SafeOutgoingTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "p", "br", "div", "span", "strong", "b", "em", "i", "u", "s",
        "ul", "ol", "li", "blockquote", "pre", "code", "hr",
        "h1", "h2", "h3", "h4", "h5", "h6", "table", "thead", "tbody", "tr", "th", "td", "a",
    };

    private static readonly HashSet<string> VoidTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "br", "hr", "img", "input", "meta", "link", "base", "area", "col", "wbr", "source",
    };

    private static readonly HashSet<string> BlockTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "br", "p", "div", "li", "tr", "blockquote", "hr", "h1", "h2", "h3", "h4", "h5", "h6",
    };

    [GeneratedRegex(@"(?:^|[;\s])(?:display\s*:\s*none|visibility\s*:\s*hidden|opacity\s*:\s*0(?:\.0+)?(?:\s*;|\s*$)|font-size\s*:\s*0(?:px|pt|em|rem|%)?(?:\s*;|\s*$))", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking, 250)]
    private static partial Regex HiddenStyleRegex();

    [GeneratedRegex(@"\bhidden(?:\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+))?(?:\s|$)", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking, 250)]
    private static partial Regex HiddenAttrRegex();

    [GeneratedRegex(@"\bstyle\s*=\s*(?:""(?<dq>[^""]*)""|'(?<sq>[^']*)')", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking, 250)]
    private static partial Regex StyleAttrRegex();

    [GeneratedRegex(@"\bhref\s*=\s*(?:""(?<dq>[^""]*)""|'(?<sq>[^']*)'|(?<uq>[^\s""'=<>`]+))", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking, 250)]
    private static partial Regex HrefAttrRegex();

    public static string ConvertHtmlToPlainText(string html, int maxOutputChars = MimeMessageBuilder.MaxExtractedBodyChars)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        ReadOnlySpan<char> span = html.Length > MaxRawHtmlInputChars
            ? html.AsSpan(0, MaxRawHtmlInputChars)
            : html.AsSpan();

        StringBuilder output = new(Math.Min(span.Length, maxOutputChars + 256));
        int i = 0;
        string? rawSkipUntilTag = null;
        int hiddenDepth = 0;

        while (i < span.Length && output.Length < maxOutputChars + 512)
        {
            int lt = span[i..].IndexOf('<');
            if (lt < 0)
            {
                if (rawSkipUntilTag is null && hiddenDepth == 0)
                {
                    AppendDecodedText(output, span[i..]);
                }

                break;
            }

            if (lt > 0 && rawSkipUntilTag is null && hiddenDepth == 0)
            {
                AppendDecodedText(output, span.Slice(i, lt));
            }

            i += lt;

            // Comentario HTML: saltar hasta "-->" incluso si contiene '>' intermedios
            if (span[i..].StartsWith("<!--", StringComparison.Ordinal))
            {
                int commentEnd = span[(i + 4)..].IndexOf("-->", StringComparison.Ordinal);
                i = commentEnd < 0 ? span.Length : i + 4 + commentEnd + 3;
                continue;
            }

            int tagEnd = FindTagClose(span, i);
            if (tagEnd < 0)
            {
                break;
            }

            ReadOnlySpan<char> tagInner = span.Slice(i + 1, tagEnd - i - 1).Trim();
            i = tagEnd + 1;

            if (tagInner.IsEmpty || tagInner[0] == '!' || tagInner[0] == '?')
            {
                continue;
            }

            bool isClosing = tagInner[0] == '/';
            ReadOnlySpan<char> nameAndAttrs = isClosing ? tagInner[1..].TrimStart() : tagInner;
            string tagName = ExtractTagName(nameAndAttrs, out ReadOnlySpan<char> attrs);
            if (tagName.Length == 0)
            {
                continue;
            }

            if (rawSkipUntilTag is not null)
            {
                if (isClosing && string.Equals(tagName, rawSkipUntilTag, StringComparison.OrdinalIgnoreCase))
                {
                    rawSkipUntilTag = null;
                }

                continue;
            }

            if (isClosing)
            {
                if (hiddenDepth > 0)
                {
                    hiddenDepth--;
                }
                else if (BlockTags.Contains(tagName))
                {
                    output.Append('\n');
                }

                continue;
            }

            bool selfClosing = tagInner[^1] == '/' || VoidTags.Contains(tagName);
            if (SkipSubtreeTags.Contains(tagName))
            {
                if (!selfClosing)
                {
                    rawSkipUntilTag = tagName;
                }

                continue;
            }

            if (hiddenDepth > 0)
            {
                if (!selfClosing)
                {
                    hiddenDepth++;
                }

                continue;
            }

            if (!attrs.IsEmpty && IsHiddenElement(attrs.ToString()))
            {
                if (!selfClosing)
                {
                    hiddenDepth = 1;
                }

                continue;
            }

            if (BlockTags.Contains(tagName))
            {
                output.Append('\n');
            }
            else if (output.Length > 0 && output[^1] is not (' ' or '\n'))
            {
                output.Append(' ');
            }
        }

        return NormalizePlainTextLines(output.ToString());
    }

    public static string SanitizeOutgoingHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        ReadOnlySpan<char> span = html.Length > MaxRawHtmlInputChars
            ? html.AsSpan(0, MaxRawHtmlInputChars)
            : html.AsSpan();

        StringBuilder sb = new(span.Length);
        int i = 0;
        string? skipSubtree = null;

        while (i < span.Length)
        {
            int lt = span[i..].IndexOf('<');
            if (lt < 0)
            {
                if (skipSubtree is null)
                {
                    sb.Append(WebUtility.HtmlEncode(span[i..].ToString()));
                }

                break;
            }

            if (lt > 0 && skipSubtree is null)
            {
                sb.Append(WebUtility.HtmlEncode(span.Slice(i, lt).ToString()));
            }

            i += lt;
            if (span[i..].StartsWith("<!--", StringComparison.Ordinal))
            {
                int commentEnd = span[(i + 4)..].IndexOf("-->", StringComparison.Ordinal);
                i = commentEnd < 0 ? span.Length : i + 4 + commentEnd + 3;
                continue;
            }

            int tagEnd = FindTagClose(span, i);
            if (tagEnd < 0)
            {
                break;
            }

            ReadOnlySpan<char> tagInner = span.Slice(i + 1, tagEnd - i - 1).Trim();
            i = tagEnd + 1;

            if (tagInner.IsEmpty || tagInner[0] == '!' || tagInner[0] == '?')
            {
                continue;
            }

            bool isClosing = tagInner[0] == '/';
            ReadOnlySpan<char> nameAndAttrs = isClosing ? tagInner[1..].TrimStart() : tagInner;
            string tagName = ExtractTagName(nameAndAttrs, out ReadOnlySpan<char> attrs).ToLowerInvariant();
            if (tagName.Length == 0)
            {
                continue;
            }

            if (skipSubtree is not null)
            {
                if (isClosing && string.Equals(tagName, skipSubtree, StringComparison.OrdinalIgnoreCase))
                {
                    skipSubtree = null;
                }

                continue;
            }

            bool selfClosing = tagInner[^1] == '/' || VoidTags.Contains(tagName);
            if (!isClosing && OutgoingDropSubtreeTags.Contains(tagName))
            {
                if (!selfClosing)
                {
                    skipSubtree = tagName;
                }

                continue;
            }

            if (!SafeOutgoingTags.Contains(tagName))
            {
                continue;
            }

            if (isClosing)
            {
                if (!VoidTags.Contains(tagName))
                {
                    sb.Append("</").Append(tagName).Append('>');
                }

                continue;
            }

            if (tagName == "a")
            {
                string? safeHref = ExtractSafeHref(attrs.ToString());
                if (safeHref is not null)
                {
                    sb.Append("<a href=\"").Append(WebUtility.HtmlEncode(safeHref)).Append("\">");
                }
                else
                {
                    sb.Append("<a>");
                }
            }
            else if (VoidTags.Contains(tagName))
            {
                sb.Append('<').Append(tagName).Append(" />");
            }
            else
            {
                sb.Append('<').Append(tagName).Append('>');
            }
        }

        return sb.ToString();
    }

    private static int FindTagClose(ReadOnlySpan<char> span, int startIndex)
    {
        char quote = '\0';
        for (int j = startIndex + 1; j < span.Length; j++)
        {
            char c = span[j];
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '>')
            {
                return j;
            }
        }

        return -1;
    }

    private static string ExtractTagName(ReadOnlySpan<char> input, out ReadOnlySpan<char> attrs)
    {
        int len = 0;
        while (len < input.Length && (char.IsAsciiLetterOrDigit(input[len]) || input[len] is '-' or ':'))
        {
            len++;
        }

        attrs = len < input.Length ? input[len..] : ReadOnlySpan<char>.Empty;
        return input[..len].ToString();
    }

    private static bool IsHiddenElement(string attrs)
    {
        if (HiddenAttrRegex().IsMatch(attrs))
        {
            return true;
        }

        Match styleMatch = StyleAttrRegex().Match(attrs);
        if (!styleMatch.Success)
        {
            return false;
        }

        string styleValue = styleMatch.Groups["dq"].Success
            ? styleMatch.Groups["dq"].Value
            : styleMatch.Groups["sq"].Value;

        return HiddenStyleRegex().IsMatch(styleValue);
    }

    private static string? ExtractSafeHref(string attrs)
    {
        if (string.IsNullOrWhiteSpace(attrs))
        {
            return null;
        }

        Match m = HrefAttrRegex().Match(attrs);
        if (!m.Success)
        {
            return null;
        }

        string raw = m.Groups["dq"].Success
            ? m.Groups["dq"].Value
            : (m.Groups["sq"].Success ? m.Groups["sq"].Value : m.Groups["uq"].Value);

        string decoded = WebUtility.HtmlDecode(raw).Trim();
        if (!Uri.TryCreate(decoded, UriKind.Absolute, out Uri? uri))
        {
            return null;
        }

        bool allowedScheme = string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Scheme, Uri.UriSchemeMailto, StringComparison.OrdinalIgnoreCase);

        return allowedScheme ? uri.AbsoluteUri : null;
    }

    private static void AppendDecodedText(StringBuilder output, ReadOnlySpan<char> rawSegment)
    {
        if (rawSegment.IsEmpty)
        {
            return;
        }

        string decoded = WebUtility.HtmlDecode(rawSegment.ToString());
        output.Append(decoded);
    }

    private static string NormalizePlainTextLines(string raw)
    {
        StringBuilder result = new(raw.Length);
        int consecutiveBlankLines = 0;

        foreach (string rawLine in raw.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n'))
        {
            string line = CollapseSpaces(rawLine).Trim();
            if (line.Length == 0)
            {
                if (result.Length > 0 && consecutiveBlankLines == 0)
                {
                    result.Append('\n');
                    consecutiveBlankLines = 1;
                }

                continue;
            }

            if (result.Length > 0 && result[^1] != '\n')
            {
                result.Append('\n');
            }
            else if (consecutiveBlankLines > 0)
            {
                result.Append('\n');
            }

            result.Append(line);
            consecutiveBlankLines = 0;
        }

        return result.ToString().Trim();
    }

    private static string CollapseSpaces(string line)
    {
        StringBuilder sb = new(line.Length);
        bool prevSpace = false;
        foreach (char ch in line)
        {
            if (ch is ' ' or '\t' or '\u00A0')
            {
                if (!prevSpace)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }
            }
            else
            {
                sb.Append(ch);
                prevSpace = false;
            }
        }

        return sb.ToString();
    }
}
