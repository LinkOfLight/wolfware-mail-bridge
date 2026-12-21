using System.Text;
using Tomlyn.Parsing;
using Tomlyn.Syntax;

namespace WolfWare.MailBridge.Core.AiClients;

internal static class TomlMcpConfigEditor
{
    private const string RootSection = "mcp_servers";

    public static bool HasServer(string content)
    {
        DocumentSyntax doc = SyntaxParser.Parse(content);
        if (doc.HasErrors)
        {
            return false;
        }

        if (HasMatchingKeyValue(doc.KeyValues, prefix: string.Empty))
        {
            return true;
        }

        foreach (TableSyntaxBase table in doc.Tables)
        {
            if (table is not TableSyntax stdTable)
            {
                continue;
            }

            string normalized = NormalizeKeyText(stdTable.Name?.ToString());
            if (IsOurRootTableName(normalized))
            {
                return true;
            }

            if (string.Equals(normalized, RootSection, StringComparison.OrdinalIgnoreCase)
                && HasMatchingKeyValue(stdTable.Items, prefix: RootSection))
            {
                return true;
            }
        }

        return false;
    }

    public static string UpsertServer(string existingContent, string mcpCommand)
    {
        DocumentSyntax doc = SyntaxParser.Parse(existingContent);
        if (doc.HasErrors)
        {
            throw new InvalidDataException("Invalid TOML syntax in config.toml.");
        }

        RemoveMatchingEntries(doc);

        string baseText = doc.ToString().TrimEnd();
        string block = AiClientSnippetGenerator.BuildTomlSnippet(mcpCommand);
        string combined = string.IsNullOrEmpty(baseText)
            ? block + "\n"
            : $"{baseText}\n\n{block}\n";

        DocumentSyntax validated = SyntaxParser.Parse(combined);
        if (validated.HasErrors)
        {
            throw new InvalidDataException("Could not generate a valid config.toml.");
        }

        return combined;
    }

    public static string RemoveServer(string existingContent)
    {
        DocumentSyntax doc = SyntaxParser.Parse(existingContent);
        if (doc.HasErrors)
        {
            throw new InvalidDataException("Invalid TOML syntax in config.toml.");
        }

        RemoveMatchingEntries(doc);
        string updated = doc.ToString();
        return string.IsNullOrWhiteSpace(updated) ? string.Empty : updated.TrimEnd() + "\n";
    }

    private static void RemoveMatchingEntries(DocumentSyntax doc)
    {
        RemoveMatchingKeyValues(doc.KeyValues, prefix: string.Empty);

        for (int i = doc.Tables.ChildrenCount - 1; i >= 0; i--)
        {
            TableSyntaxBase? table = doc.Tables.GetChild(i);
            if (table is not TableSyntax stdTable)
            {
                continue;
            }

            string normalized = NormalizeKeyText(stdTable.Name?.ToString());
            if (IsOurTableOrSubtableName(normalized))
            {
                doc.Tables.RemoveChildAt(i);
                continue;
            }

            if (string.Equals(normalized, RootSection, StringComparison.OrdinalIgnoreCase))
            {
                RemoveMatchingKeyValues(stdTable.Items, prefix: RootSection);
            }
        }
    }

    private static bool HasMatchingKeyValue(SyntaxList<KeyValueSyntax> list, string prefix)
    {
        for (int i = 0; i < list.ChildrenCount; i++)
        {
            KeyValueSyntax? kv = list.GetChild(i);
            if (kv is not null && IsMatchingKey(kv, prefix))
            {
                return true;
            }
        }

        return false;
    }

    private static void RemoveMatchingKeyValues(SyntaxList<KeyValueSyntax> list, string prefix)
    {
        for (int i = list.ChildrenCount - 1; i >= 0; i--)
        {
            KeyValueSyntax? kv = list.GetChild(i);
            if (kv is not null && IsMatchingKey(kv, prefix))
            {
                list.RemoveChildAt(i);
            }
        }
    }

    private static bool IsMatchingKey(KeyValueSyntax kv, string prefix)
    {
        string key = NormalizeKeyText(kv.Key?.ToString());
        if (key.Length == 0)
        {
            return false;
        }

        string fullKey = string.IsNullOrEmpty(prefix) ? key : $"{prefix}.{key}";
        return IsOurTableOrSubtableName(fullKey);
    }

    private static bool IsOurRootTableName(string normalized) =>
        string.Equals(normalized, $"{RootSection}.{AiClientRegistry.ServerKey}", StringComparison.OrdinalIgnoreCase);

    private static bool IsOurTableOrSubtableName(string normalized)
    {
        string root = $"{RootSection}.{AiClientRegistry.ServerKey}";
        return string.Equals(normalized, root, StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith(root + ".", StringComparison.OrdinalIgnoreCase);
    }

    // Normaliza identificadores TOML eliminando espacios, tabuladores (\t) y comillas envolventes de cada segmento
    private static string NormalizeKeyText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        StringBuilder sb = new(raw.Length);
        foreach (char ch in raw)
        {
            if (char.IsWhiteSpace(ch) || ch is '"' or '\'')
            {
                continue;
            }

            sb.Append(ch);
        }

        return sb.ToString();
    }
}
