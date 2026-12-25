using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Mail;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Accounts;

public static class FolderAccessPolicy
{
    private static readonly char[] FolderSeparators = [',', ';', '\r', '\n'];
    private static readonly char[] PathDelimiters = ['/', '.', '\\'];

    public static PermissionDecision Evaluate(
        MailAccount account,
        FolderRole role,
        string fullName,
        string name,
        MailExecutionOrigin origin,
        AppLanguage? language = null)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (origin == MailExecutionOrigin.DesktopApp)
        {
            return new PermissionDecision(PermissionOutcome.Allowed);
        }

        AccountPermissions permissions = account.EffectivePermissions;
        if (permissions.BlockSpamFolder && role == FolderRole.Junk)
        {
            return new PermissionDecision(
                PermissionOutcome.Denied,
                AppLocalization.Format("Perm_SpamFolderBlocked", language, fullName));
        }

        if (IsHiddenByRule(permissions.HiddenFolders, fullName, name))
        {
            return new PermissionDecision(
                PermissionOutcome.Denied,
                AppLocalization.Format("Perm_HiddenFolderBlocked", language, fullName));
        }

        return new PermissionDecision(PermissionOutcome.Allowed);
    }

    public static bool IsVisible(
        MailAccount account,
        FolderRole role,
        string fullName,
        string name,
        MailExecutionOrigin origin) =>
        Evaluate(account, role, fullName, name, origin).IsAllowed;

    public static IReadOnlyList<string> ParseHiddenFoldersInput(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        return raw
            .Split(FolderSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(50)
            .ToArray();
    }

    public static string FormatHiddenFolders(IReadOnlyList<string>? hiddenFolders) =>
        hiddenFolders is null || hiddenFolders.Count == 0
            ? string.Empty
            : string.Join(", ", hiddenFolders.Where(s => !string.IsNullOrWhiteSpace(s)));

    private static bool IsHiddenByRule(IReadOnlyList<string>? hiddenFolders, string fullName, string name)
    {
        if (hiddenFolders is null || hiddenFolders.Count == 0)
        {
            return false;
        }

        string normalizedFull = fullName.Trim();
        string normalizedName = name.Trim();
        string[] fullSegments = SplitPathSegments(normalizedFull);

        foreach (string rawEntry in hiddenFolders)
        {
            if (string.IsNullOrWhiteSpace(rawEntry))
            {
                continue;
            }

            string entry = rawEntry.Trim();
            if (string.Equals(normalizedFull, entry, StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalizedName, entry, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string[] ruleSegments = SplitPathSegments(entry);
            if (ruleSegments.Length == 0)
            {
                continue;
            }

            if (ruleSegments.Length == 1)
            {
                // Regla de 1 segmento (ej. "Bancos"): bloquea Bancos, INBOX.Bancos, INBOX.Bancos.Extractos y Trabajo/Bancos/2026
                if (fullSegments.Any(seg => string.Equals(seg, ruleSegments[0], StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
            else if (MatchesSegmentSubsequence(fullSegments, ruleSegments))
            {
                // Regla multi-segmento (ej. "Nóminas/2026"): coincide con INBOX.Nóminas.2026 o Nóminas/2026/Enero sin importar delimitador
                return true;
            }
        }

        return false;
    }

    private static string[] SplitPathSegments(string value) =>
        value.Split(PathDelimiters, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool MatchesSegmentSubsequence(string[] fullSegments, string[] ruleSegments)
    {
        if (fullSegments.Length < ruleSegments.Length)
        {
            return false;
        }

        // Comprobar desde índice 0 o ignorando prefijo namespace estándar INBOX.*
        int maxStart = fullSegments.Length - ruleSegments.Length;
        for (int start = 0; start <= maxStart; start++)
        {
            if (start > 0 && !(start == 1 && string.Equals(fullSegments[0], "INBOX", StringComparison.OrdinalIgnoreCase)))
            {
                break;
            }

            bool allMatch = true;
            for (int j = 0; j < ruleSegments.Length; j++)
            {
                if (!string.Equals(fullSegments[start + j], ruleSegments[j], StringComparison.OrdinalIgnoreCase))
                {
                    allMatch = false;
                    break;
                }
            }

            if (allMatch)
            {
                return true;
            }
        }

        return false;
    }
}
