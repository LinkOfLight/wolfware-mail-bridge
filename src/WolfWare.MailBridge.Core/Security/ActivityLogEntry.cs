namespace WolfWare.MailBridge.Core.Security;

public sealed record ActivityLogEntry(
    DateTimeOffset TimestampUtc,
    string Source,
    string Action,
    string Summary,
    string? AccountId = null,
    string? AccountLabel = null,
    bool Succeeded = true);
