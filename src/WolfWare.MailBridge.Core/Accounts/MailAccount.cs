namespace WolfWare.MailBridge.Core.Accounts;

public enum MailSecurityMode
{
    SslTls = 0,
    StartTls = 1,
}

public enum AccountPermissionLevel
{
    ReadOnly = 0,
    ReadAndDrafts = 1,
    FullAccess = 2,
}

public sealed record AccountPermissions(
    AccountPermissionLevel Level = AccountPermissionLevel.FullAccess,
    bool RequireConfirmationBeforeSendOrDelete = true)
{
    public bool IsFullAutonomousMode =>
        Level == AccountPermissionLevel.FullAccess && !RequireConfirmationBeforeSendOrDelete;

    public static AccountPermissions ReadOnlyPreset =>
        new(AccountPermissionLevel.ReadOnly, RequireConfirmationBeforeSendOrDelete: true);

    public static AccountPermissions FullAutonomousPreset =>
        new(AccountPermissionLevel.FullAccess, RequireConfirmationBeforeSendOrDelete: false);
}

public sealed record ServerEndpoint(
    string Host,
    int Port,
    MailSecurityMode Security);

public sealed record MailAccount(
    string Id,
    string DisplayName,
    string EmailAddress,
    string Domain,
    string Username,
    ServerEndpoint Imap,
    ServerEndpoint Smtp,
    string? WebmailUrl = null,
    bool IsDefault = false,
    bool IsEnabled = true,
    AccountPermissions? Permissions = null,
    DateTimeOffset CreatedAtUtc = default,
    DateTimeOffset UpdatedAtUtc = default,
    DateTimeOffset? LastCheckedAtUtc = null,
    int? LastKnownTotalMessages = null,
    int? LastKnownUnreadMessages = null)
{
    public AccountPermissions EffectivePermissions => Permissions ?? new AccountPermissions();

    public string FriendlyLabel =>
        string.IsNullOrWhiteSpace(DisplayName) ? EmailAddress : $"{DisplayName} ({EmailAddress})";
}
