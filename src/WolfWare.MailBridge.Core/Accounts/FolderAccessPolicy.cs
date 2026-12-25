using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Mail;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Accounts;

public static class FolderAccessPolicy
{
    private static readonly char[] FolderSeparators = [',', ';', '\r', '\n'];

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

            if (normalizedFull.StartsWith(entry + "/", StringComparison.OrdinalIgnoreCase)
                || normalizedFull.StartsWith(entry + ".", StringComparison.OrdinalIgnoreCase)
                || normalizedFull.StartsWith(entry + "\\", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
