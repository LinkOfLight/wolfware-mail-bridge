using WolfWare.MailBridge.Core.Accounts;

namespace WolfWare.MailBridge.Core.Autodiscover;

public sealed record SrvRecord(string Target, int Port, int Priority, int Weight);

public sealed record ParsedAutoconfig(
    ServerEndpoint? Imap,
    ServerEndpoint? Smtp,
    string? ResolvedUsername,
    string? WebmailUrl);

public sealed record ParsedOutlookAutodiscover(
    ServerEndpoint? Imap,
    ServerEndpoint? Smtp,
    string? ResolvedUsername,
    Uri? RedirectUrl,
    string? RedirectEmail);

public sealed record AutodiscoverRequest(
    string EmailAddress,
    string Password,
    bool UseIspdbFallback = false);

public sealed record AutodiscoverProgress(string Stage, string Message);

public sealed record ConnectionTestResult(
    bool Succeeded,
    bool ImapSucceeded,
    bool SmtpSucceeded,
    string Message,
    string? ImapError = null,
    string? SmtpError = null);

public sealed record AutodiscoverResult(
    bool Succeeded,
    bool CredentialsVerified,
    string DiscoverySource,
    ServerEndpoint? Imap,
    ServerEndpoint? Smtp,
    string? Username,
    string? WebmailUrl,
    string Message,
    IReadOnlyList<string> AttemptedSteps);
