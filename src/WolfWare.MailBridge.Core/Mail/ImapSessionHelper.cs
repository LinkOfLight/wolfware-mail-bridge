using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Autodiscover;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Mail;

public sealed class ImapSessionHelper
{
    private const int OperationTimeoutMs = 20_000;

    private readonly AccountStore _accountStore;
    private readonly AppPreferencesStore? _preferencesStore;
    private readonly AppDataPaths? _paths;
    private readonly MailExecutionContext _executionContext;

    public ImapSessionHelper(
        AccountStore accountStore,
        AppPreferencesStore? preferencesStore = null,
        AppDataPaths? paths = null,
        MailExecutionContext? executionContext = null)
    {
        _accountStore = accountStore ?? throw new ArgumentNullException(nameof(accountStore));
        _preferencesStore = preferencesStore;
        _paths = paths;
        _executionContext = executionContext ?? new MailExecutionContext(MailExecutionOrigin.DesktopApp);
    }

    public MailExecutionOrigin ExecutionOrigin => _executionContext.Origin;

    public string ActivitySourceLabel =>
        _executionContext.IsMcpAi && McpCallerScopeAmbient.Current is { CallerLabel.Length: > 0 } scope
            ? scope.CallerLabel
            : AppLocalization.Get("Mail_ActivitySource");

    public void EnsureAiAccessNotPaused()
    {
        if (!_executionContext.IsMcpAi || _preferencesStore is null)
        {
            return;
        }

        if (_preferencesStore.LoadStrict().IsAiAccessPaused)
        {
            throw new MailPermissionException(
                new PermissionDecision(PermissionOutcome.Denied, AppLocalization.Get("Perm_AiAccessGloballyPaused")));
        }
    }

    public void EnsureFolderAccessible(MailAccount account, IMailFolder folder)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(folder);

        FolderRole role = SpecialFolderResolver.Classify(folder.Attributes, folder.FullName, folder.Name);
        PermissionDecision decision = FolderAccessPolicy.Evaluate(
            account,
            role,
            folder.FullName,
            folder.Name,
            _executionContext.Origin);

        if (!decision.IsAllowed)
        {
            throw new MailPermissionException(decision);
        }
    }

    public bool IsFolderVisible(MailAccount account, FolderRole role, string fullName, string name) =>
        FolderAccessPolicy.IsVisible(account, role, fullName, name, _executionContext.Origin);

    public string? ResolveAllowedOutgoingAttachmentsDirectory()
    {
        if (!_executionContext.IsMcpAi || _preferencesStore is null || _paths is null)
        {
            return null;
        }

        AppPreferences prefs = _preferencesStore.LoadStrict();
        if (!prefs.RestrictOutgoingAttachmentsToFolder)
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(prefs.OutgoingAttachmentsDirectory)
            ? _paths.DefaultOutgoingAttachmentsDirectory
            : prefs.OutgoingAttachmentsDirectory.Trim();
    }

    public async Task<(MailAccount Account, string Password)> ResolveAndAuthorizeAsync(
        string? accountSelector,
        MailOperationKind operation,
        bool userConfirmed = false,
        CancellationToken cancellationToken = default)
    {
        EnsureAiAccessNotPaused();
        MailAccount account = await ResolveAccountOrThrowAsync(accountSelector, cancellationToken).ConfigureAwait(false);
        PermissionDecision decision = PermissionGuard.Evaluate(account, operation, userConfirmed);
        if (!decision.IsAllowed)
        {
            throw new MailPermissionException(decision);
        }

        string password = await ResolvePasswordOrThrowAsync(account, cancellationToken).ConfigureAwait(false);
        return (account, password);
    }

    public async Task<(MailAccount Account, string Password, PermissionDecision Decision)> ResolveWithDecisionAsync(
        string? accountSelector,
        MailOperationKind operation,
        bool userConfirmed = false,
        bool hasAttachments = false,
        CancellationToken cancellationToken = default)
    {
        EnsureAiAccessNotPaused();
        MailAccount account = await ResolveAccountOrThrowAsync(accountSelector, cancellationToken).ConfigureAwait(false);
        PermissionDecision decision = PermissionGuard.Evaluate(
            account,
            operation,
            userConfirmed,
            hasAttachments: hasAttachments);
        if (decision.Outcome == PermissionOutcome.Denied)
        {
            throw new MailPermissionException(decision);
        }

        string password = await ResolvePasswordOrThrowAsync(account, cancellationToken).ConfigureAwait(false);
        return (account, password, decision);
    }

    public static async Task<ImapClient> ConnectImapAsync(
        MailAccount account,
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentException.ThrowIfNullOrEmpty(password);

        ImapClient client = new()
        {
            Timeout = OperationTimeoutMs,
            CheckCertificateRevocation = true,
        };

        try
        {
            await client.ConnectAsync(
                account.Imap.Host,
                account.Imap.Port,
                MailKitConnectionProbe.ToSecureSocketOptions(account.Imap.Security),
                cancellationToken).ConfigureAwait(false);

            await client.AuthenticateAsync(account.Username, password, cancellationToken).ConfigureAwait(false);
            return client;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            client.Dispose();
            throw;
        }
        catch (Exception ex)
        {
            client.Dispose();
            throw new InvalidOperationException(HumanErrorMapper.Map(ex, AppLocalization.Get("Probe_IncomingLabel")), ex);
        }
    }

    public static async Task<SmtpClient> ConnectSmtpAsync(
        MailAccount account,
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentException.ThrowIfNullOrEmpty(password);

        SmtpClient client = new()
        {
            Timeout = OperationTimeoutMs,
            CheckCertificateRevocation = true,
        };

        try
        {
            await client.ConnectAsync(
                account.Smtp.Host,
                account.Smtp.Port,
                MailKitConnectionProbe.ToSecureSocketOptions(account.Smtp.Security),
                cancellationToken).ConfigureAwait(false);

            await client.AuthenticateAsync(account.Username, password, cancellationToken).ConfigureAwait(false);
            return client;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            client.Dispose();
            throw;
        }
        catch (Exception ex)
        {
            client.Dispose();
            throw new InvalidOperationException(HumanErrorMapper.Map(ex, AppLocalization.Get("Probe_OutgoingLabel")), ex);
        }
    }

    public static IMailFolder GetPersonalRootFolder(ImapClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        return client.PersonalNamespaces.Count > 0
            ? client.GetFolder(client.PersonalNamespaces[0])
            : (client.Inbox.ParentFolder ?? client.Inbox);
    }

    public static async Task<IReadOnlyList<IMailFolder>> GetAllPersonalFoldersAsync(
        ImapClient client,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);

        List<IMailFolder> result = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        if (client.Inbox is not null && seen.Add(client.Inbox.FullName))
        {
            result.Add(client.Inbox);
        }

        if (client.PersonalNamespaces.Count > 0)
        {
            IList<IMailFolder> folders = await client
                .GetFoldersAsync(client.PersonalNamespaces[0], subscribedOnly: false, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            foreach (IMailFolder folder in folders)
            {
                if (seen.Add(folder.FullName))
                {
                    result.Add(folder);
                }
            }
        }

        return result;
    }

    public static async Task<IMailFolder> ResolveFolderAsync(
        ImapClient client,
        string? folderSelector,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);

        if (string.IsNullOrWhiteSpace(folderSelector)
            || string.Equals(folderSelector.Trim(), "INBOX", StringComparison.OrdinalIgnoreCase))
        {
            return client.Inbox;
        }

        IReadOnlyList<IMailFolder> allFolders = await GetAllPersonalFoldersAsync(client, cancellationToken).ConfigureAwait(false);
        return ResolveFolderFromList(client, allFolders, folderSelector);
    }

    public static IMailFolder ResolveFolderFromList(
        ImapClient client,
        IReadOnlyList<IMailFolder> allFolders,
        string? folderSelector)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(allFolders);

        if (string.IsNullOrWhiteSpace(folderSelector)
            || string.Equals(folderSelector.Trim(), "INBOX", StringComparison.OrdinalIgnoreCase))
        {
            return client.Inbox;
        }

        string trimmed = folderSelector.Trim();

        IMailFolder? exact = allFolders.FirstOrDefault(f =>
            string.Equals(f.FullName, trimmed, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact;
        }

        FolderRole? requestedRole = SpecialFolderResolver.TryParseRequestedRole(trimmed);
        if (requestedRole is not null)
        {
            IMailFolder? byRole = FindFolderByRole(client, allFolders, requestedRole.Value);
            if (byRole is not null)
            {
                return byRole;
            }
        }

        IMailFolder? byName = allFolders.FirstOrDefault(f =>
            string.Equals(f.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (byName is not null)
        {
            return byName;
        }

        throw new InvalidOperationException(AppLocalization.Format("Mail_FolderNotFound", trimmed));
    }

    public static IMailFolder? FindFolderByRole(
        ImapClient client,
        IReadOnlyList<IMailFolder> allFolders,
        FolderRole role)
    {
        if (role == FolderRole.Inbox)
        {
            return client.Inbox;
        }

        if (client.Capabilities.Contains(ImapCapability.SpecialUse)
            || client.Capabilities.Contains(ImapCapability.XList))
        {
            SpecialFolder? special = role switch
            {
                FolderRole.Sent => SpecialFolder.Sent,
                FolderRole.Drafts => SpecialFolder.Drafts,
                FolderRole.Trash => SpecialFolder.Trash,
                FolderRole.Junk => SpecialFolder.Junk,
                FolderRole.Archive => SpecialFolder.Archive,
                _ => null,
            };

            if (special is not null)
            {
                IMailFolder? native = client.GetFolder(special.Value);
                if (native is not null)
                {
                    return native;
                }
            }
        }

        return allFolders.FirstOrDefault(f =>
            CanHoldMessages(f)
            && SpecialFolderResolver.Classify(f.Attributes, f.FullName, f.Name) == role);
    }

    public static bool CanHoldMessages(IMailFolder folder) =>
        !folder.Attributes.HasFlag(FolderAttributes.NoSelect)
        && !folder.Attributes.HasFlag(FolderAttributes.NonExistent);

    private async Task<MailAccount> ResolveAccountOrThrowAsync(string? accountSelector, CancellationToken cancellationToken)
    {
        IReadOnlySet<string>? allowedIds = _executionContext.IsMcpAi
            ? McpCallerScopeAmbient.Current?.AllowedAccountIds
            : null;

        return await _accountStore.ResolveAccountAsync(accountSelector, allowedIds, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(accountSelector)
                    ? AppLocalization.Get("Mail_NoAccountsConfigured")
                    : AppLocalization.Format("Mail_AccountNotFound", accountSelector));
    }

    private async Task<string> ResolvePasswordOrThrowAsync(MailAccount account, CancellationToken cancellationToken) =>
        await _accountStore.GetPasswordAsync(account.Id, cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException(AppLocalization.Format("Mail_PasswordMissing", account.FriendlyLabel));
}

public sealed class MailPermissionException : InvalidOperationException
{
    public MailPermissionException(PermissionDecision decision)
        : base(decision?.Reason ?? AppLocalization.Get("Mail_PermissionDeniedFallback"))
    {
        Decision = decision ?? throw new ArgumentNullException(nameof(decision));
    }

    public PermissionDecision Decision { get; }
}
