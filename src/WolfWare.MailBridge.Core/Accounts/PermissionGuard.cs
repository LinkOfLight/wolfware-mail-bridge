using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.Accounts;

public enum MailOperationKind
{
    Read = 0,
    Draft = 1,
    Organize = 2,
    Send = 3,
    DeletePermanently = 4,
    DeleteDraft = 5,
}

public enum PermissionOutcome
{
    Allowed = 0,
    CreateDraftInsteadOfSend = 1,
    RequiresConfirmation = 2,
    Denied = 3,
}

public sealed record PermissionDecision(PermissionOutcome Outcome, string? Reason = null)
{
    public bool IsAllowed => Outcome == PermissionOutcome.Allowed;
}

public static class PermissionGuard
{
    public static PermissionDecision Evaluate(
        MailAccount account,
        MailOperationKind operation,
        bool userConfirmed = false,
        AppLanguage? language = null,
        bool hasAttachments = false)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (!account.IsEnabled)
        {
            return new PermissionDecision(
                PermissionOutcome.Denied,
                AppLocalization.Format("Perm_AccountPaused", language, account.FriendlyLabel));
        }

        AccountPermissions permissions = account.EffectivePermissions;

        if (operation == MailOperationKind.Read)
        {
            return new PermissionDecision(PermissionOutcome.Allowed);
        }

        if (permissions.Level == AccountPermissionLevel.ReadOnly)
        {
            return new PermissionDecision(
                PermissionOutcome.Denied,
                AppLocalization.Format("Perm_ReadOnly", language, account.FriendlyLabel));
        }

        if (operation == MailOperationKind.Draft)
        {
            return new PermissionDecision(PermissionOutcome.Allowed);
        }

        if (operation == MailOperationKind.DeleteDraft)
        {
            if (permissions.RequireConfirmationBeforeSendOrDelete && !userConfirmed)
            {
                return new PermissionDecision(
                    PermissionOutcome.RequiresConfirmation,
                    AppLocalization.Get("Perm_ConfirmDelete", language));
            }

            return new PermissionDecision(PermissionOutcome.Allowed);
        }

        if (permissions.Level == AccountPermissionLevel.ReadAndDrafts)
        {
            if (operation == MailOperationKind.Send)
            {
                return new PermissionDecision(
                    PermissionOutcome.CreateDraftInsteadOfSend,
                    AppLocalization.Format("Perm_ReadAndDrafts_Send", language, account.FriendlyLabel));
            }

            return new PermissionDecision(
                PermissionOutcome.Denied,
                AppLocalization.Format("Perm_ReadAndDrafts_Organize", language, account.FriendlyLabel));
        }

        if (operation == MailOperationKind.Send && hasAttachments && permissions.RequireConfirmationForAttachments && !userConfirmed)
        {
            return new PermissionDecision(
                PermissionOutcome.CreateDraftInsteadOfSend,
                AppLocalization.Get("Perm_ConfirmSendAttachments", language));
        }

        if (permissions.RequireConfirmationBeforeSendOrDelete && !userConfirmed)
        {
            if (operation == MailOperationKind.Send)
            {
                return new PermissionDecision(
                    PermissionOutcome.CreateDraftInsteadOfSend,
                    AppLocalization.Get("Perm_ConfirmSend", language));
            }

            if (operation == MailOperationKind.DeletePermanently)
            {
                return new PermissionDecision(
                    PermissionOutcome.RequiresConfirmation,
                    AppLocalization.Get("Perm_ConfirmDelete", language));
            }
        }

        return new PermissionDecision(PermissionOutcome.Allowed);
    }
}
