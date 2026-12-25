using MailKit;
using MailKit.Net.Imap;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Mail;

public sealed class ImapOrganizeService : IMailOrganizeService
{
    private readonly ImapSessionHelper _session;
    private readonly ActivityLogStore _activityLog;

    public ImapOrganizeService(ImapSessionHelper session, ActivityLogStore activityLog)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _activityLog = activityLog ?? throw new ArgumentNullException(nameof(activityLog));
    }

    public async Task<OperationSummaryResult> MarkEmailsAsync(
        string folder,
        IReadOnlyList<uint> uids,
        bool? isRead = null,
        bool? isFlagged = null,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        UniqueId[] uniqueIds = ValidateUids(uids);
        if (isRead is null && isFlagged is null)
        {
            throw new ArgumentException(AppLocalization.Get("Mail_SpecifyFlagErr"));
        }

        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Organize, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IMailFolder mailFolder = await ImapSessionHelper.ResolveFolderAsync(client, folder, cancellationToken).ConfigureAwait(false);
        _session.EnsureFolderAccessible(account, mailFolder);
        await mailFolder.OpenAsync(FolderAccess.ReadWrite, cancellationToken).ConfigureAwait(false);

        if (isRead is true)
        {
            await mailFolder.AddFlagsAsync(uniqueIds, MessageFlags.Seen, silent: true, cancellationToken).ConfigureAwait(false);
        }
        else if (isRead is false)
        {
            await mailFolder.RemoveFlagsAsync(uniqueIds, MessageFlags.Seen, silent: true, cancellationToken).ConfigureAwait(false);
        }

        if (isFlagged is true)
        {
            await mailFolder.AddFlagsAsync(uniqueIds, MessageFlags.Flagged, silent: true, cancellationToken).ConfigureAwait(false);
        }
        else if (isFlagged is false)
        {
            await mailFolder.RemoveFlagsAsync(uniqueIds, MessageFlags.Flagged, silent: true, cancellationToken).ConfigureAwait(false);
        }

        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        string summary = AppLocalization.Format("Mail_MarkSummary", uniqueIds.Length, mailFolder.FullName);
        await _activityLog.AppendAsync(_session.ActivitySourceLabel, "mark_emails", summary, account.Id, account.FriendlyLabel, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new OperationSummaryResult(true, uniqueIds.Length, summary);
    }

    public async Task<OperationSummaryResult> MoveEmailsAsync(
        string sourceFolder,
        string destinationFolder,
        IReadOnlyList<uint> uids,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        UniqueId[] uniqueIds = ValidateUids(uids);
        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Organize, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<IMailFolder> allFolders = await ImapSessionHelper.GetAllPersonalFoldersAsync(client, cancellationToken).ConfigureAwait(false);
        IMailFolder source = ImapSessionHelper.ResolveFolderFromList(client, allFolders, sourceFolder);
        IMailFolder destination = ImapSessionHelper.ResolveFolderFromList(client, allFolders, destinationFolder);
        _session.EnsureFolderAccessible(account, source);
        _session.EnsureFolderAccessible(account, destination);

        if (string.Equals(source.FullName, destination.FullName, StringComparison.OrdinalIgnoreCase))
        {
            await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
            return new OperationSummaryResult(true, 0, AppLocalization.Format("Mail_AlreadyInFolderSummary", destination.FullName));
        }

        await source.OpenAsync(FolderAccess.ReadWrite, cancellationToken).ConfigureAwait(false);
        await source.MoveToAsync(uniqueIds, destination, cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        string summary = AppLocalization.Format("Mail_MoveSummary", uniqueIds.Length, source.FullName, destination.FullName);
        await _activityLog.AppendAsync(_session.ActivitySourceLabel, "move_emails", summary, account.Id, account.FriendlyLabel, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new OperationSummaryResult(true, uniqueIds.Length, summary);
    }

    public async Task<OperationSummaryResult> CopyEmailsAsync(
        string sourceFolder,
        string destinationFolder,
        IReadOnlyList<uint> uids,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        UniqueId[] uniqueIds = ValidateUids(uids);
        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Organize, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<IMailFolder> allFolders = await ImapSessionHelper.GetAllPersonalFoldersAsync(client, cancellationToken).ConfigureAwait(false);
        IMailFolder source = ImapSessionHelper.ResolveFolderFromList(client, allFolders, sourceFolder);
        IMailFolder destination = ImapSessionHelper.ResolveFolderFromList(client, allFolders, destinationFolder);
        _session.EnsureFolderAccessible(account, source);
        _session.EnsureFolderAccessible(account, destination);

        await source.OpenAsync(FolderAccess.ReadOnly, cancellationToken).ConfigureAwait(false);
        await source.CopyToAsync(uniqueIds, destination, cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        string summary = AppLocalization.Format("Mail_CopySummary", uniqueIds.Length, source.FullName, destination.FullName);
        await _activityLog.AppendAsync(_session.ActivitySourceLabel, "copy_emails", summary, account.Id, account.FriendlyLabel, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new OperationSummaryResult(true, uniqueIds.Length, summary);
    }

    public async Task<OperationSummaryResult> CreateFolderAsync(
        string folderName,
        string? parentFolder = null,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderName);
        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Organize, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IMailFolder parent = string.IsNullOrWhiteSpace(parentFolder)
            ? ImapSessionHelper.GetPersonalRootFolder(client)
            : await ImapSessionHelper.ResolveFolderAsync(client, parentFolder, cancellationToken).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(parentFolder))
        {
            _session.EnsureFolderAccessible(account, parent);
        }

        string trimmedName = folderName.Trim();
        IMailFolder? created = await parent.CreateAsync(trimmedName, isMessageFolder: true, cancellationToken).ConfigureAwait(false);
        if (created is null)
        {
            throw new InvalidOperationException(AppLocalization.Format("Mail_CreateFolderErr", trimmedName));
        }

        await created.SubscribeAsync(cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        string summary = AppLocalization.Format("Mail_CreateFolderSummary", created.FullName);
        await _activityLog.AppendAsync(_session.ActivitySourceLabel, "create_folder", summary, account.Id, account.FriendlyLabel, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new OperationSummaryResult(true, 1, summary);
    }

    public async Task<OperationSummaryResult> RenameFolderAsync(
        string currentFolder,
        string newName,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currentFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(newName);

        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Organize, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IMailFolder folder = await ImapSessionHelper.ResolveFolderAsync(client, currentFolder, cancellationToken).ConfigureAwait(false);
        _session.EnsureFolderAccessible(account, folder);

        FolderRole role = SpecialFolderResolver.Classify(folder.Attributes, folder.FullName, folder.Name);
        if (role != FolderRole.Custom)
        {
            throw new InvalidOperationException(AppLocalization.Format("Mail_RenameProtectedErr", folder.FullName));
        }

        IMailFolder parent = folder.ParentFolder ?? ImapSessionHelper.GetPersonalRootFolder(client);
        string oldFullName = folder.FullName;
        await folder.RenameAsync(parent, newName.Trim(), cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        string summary = AppLocalization.Format("Mail_RenameSummary", oldFullName, folder.FullName);
        await _activityLog.AppendAsync(_session.ActivitySourceLabel, "rename_folder", summary, account.Id, account.FriendlyLabel, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new OperationSummaryResult(true, 1, summary);
    }

    public async Task<OperationSummaryResult> DeleteFolderAsync(
        string folderName,
        bool userConfirmed = false,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderName);
        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.DeletePermanently, userConfirmed, cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IMailFolder folder = await ImapSessionHelper.ResolveFolderAsync(client, folderName, cancellationToken).ConfigureAwait(false);
        _session.EnsureFolderAccessible(account, folder);

        FolderRole role = SpecialFolderResolver.Classify(folder.Attributes, folder.FullName, folder.Name);
        if (role != FolderRole.Custom)
        {
            throw new InvalidOperationException(AppLocalization.Format("Mail_DeleteProtectedErr", folder.FullName));
        }

        string removedName = folder.FullName;
        await folder.DeleteAsync(cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        string summary = AppLocalization.Format("Mail_DeleteFolderSummary", removedName);
        await _activityLog.AppendAsync(_session.ActivitySourceLabel, "delete_folder", summary, account.Id, account.FriendlyLabel, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new OperationSummaryResult(true, 1, summary);
    }

    public async Task<OperationSummaryResult> TrashEmailsAsync(
        string sourceFolder,
        IReadOnlyList<uint> uids,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        UniqueId[] uniqueIds = ValidateUids(uids);
        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Organize, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<IMailFolder> allFolders = await ImapSessionHelper.GetAllPersonalFoldersAsync(client, cancellationToken).ConfigureAwait(false);
        IMailFolder source = ImapSessionHelper.ResolveFolderFromList(client, allFolders, sourceFolder);
        _session.EnsureFolderAccessible(account, source);
        IMailFolder? trash = ImapSessionHelper.FindFolderByRole(client, allFolders, FolderRole.Trash);

        if (trash is null)
        {
            throw new InvalidOperationException(AppLocalization.Get("Mail_NoTrashFolderErr"));
        }

        _session.EnsureFolderAccessible(account, trash);

        if (string.Equals(source.FullName, trash.FullName, StringComparison.OrdinalIgnoreCase))
        {
            await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
            return new OperationSummaryResult(true, 0, AppLocalization.Format("Mail_AlreadyInFolderSummary", trash.FullName));
        }

        await source.OpenAsync(FolderAccess.ReadWrite, cancellationToken).ConfigureAwait(false);
        await source.MoveToAsync(uniqueIds, trash, cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        string summary = AppLocalization.Format("Mail_TrashSummary", uniqueIds.Length, trash.FullName);
        await _activityLog.AppendAsync(_session.ActivitySourceLabel, "trash_emails", summary, account.Id, account.FriendlyLabel, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new OperationSummaryResult(true, uniqueIds.Length, summary);
    }

    public async Task<OperationSummaryResult> DeleteEmailsPermanentlyAsync(
        string folder,
        IReadOnlyList<uint> uids,
        bool userConfirmed = false,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        UniqueId[] uniqueIds = ValidateUids(uids);
        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.DeletePermanently, userConfirmed, cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IMailFolder mailFolder = await ImapSessionHelper.ResolveFolderAsync(client, folder, cancellationToken).ConfigureAwait(false);
        _session.EnsureFolderAccessible(account, mailFolder);
        await mailFolder.OpenAsync(FolderAccess.ReadWrite, cancellationToken).ConfigureAwait(false);

        await mailFolder.AddFlagsAsync(uniqueIds, MessageFlags.Deleted, silent: true, cancellationToken).ConfigureAwait(false);
        await mailFolder.ExpungeAsync(uniqueIds, cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        string summary = AppLocalization.Format("Mail_PermanentDeleteSummary", uniqueIds.Length, mailFolder.FullName);
        await _activityLog.AppendAsync(_session.ActivitySourceLabel, "delete_emails_permanently", summary, account.Id, account.FriendlyLabel, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new OperationSummaryResult(true, uniqueIds.Length, summary);
    }

    private static UniqueId[] ValidateUids(IReadOnlyList<uint> uids)
    {
        ArgumentNullException.ThrowIfNull(uids);
        uint[] valid = uids.Where(id => id > 0).Distinct().ToArray();
        if (valid.Length == 0)
        {
            throw new ArgumentException(AppLocalization.Get("Mail_NoUidsErr"), nameof(uids));
        }

        return valid.Select(id => new UniqueId(id)).ToArray();
    }
}
