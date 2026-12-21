using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MimeKit;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Mail;

/// <remarks>
/// El filtro hasAttachments escanea en lotes de 250 UIDs hasta los 2 500 correos más recientes sin mantener caché en disco.
/// </remarks>
public sealed class ImapReadService : IMailReadService
{
    private const int AttachmentFilterBatchSize = 250;
    private const int MaxAttachmentFilterCandidates = 2_500;

    private readonly ImapSessionHelper _session;
    private readonly AccountStore _accountStore;
    private readonly ActivityLogStore _activityLog;
    private readonly AppDataPaths _paths;
    private readonly TimeProvider _timeProvider;

    public ImapReadService(
        ImapSessionHelper session,
        AccountStore accountStore,
        ActivityLogStore activityLog,
        AppDataPaths paths,
        TimeProvider? timeProvider = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _accountStore = accountStore ?? throw new ArgumentNullException(nameof(accountStore));
        _activityLog = activityLog ?? throw new ArgumentNullException(nameof(activityLog));
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<MailboxStats> GetMailboxStatsAsync(string? accountSelector = null, CancellationToken cancellationToken = default)
    {
        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Read, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        List<FolderInfo> folderInfos = await CollectFolderStatusesAsync(client, cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        int total = folderInfos.Where(f => f.CanHoldMessages && f.Role != FolderRole.Archive).Sum(f => f.TotalMessages);
        int inbox = folderInfos.Where(f => f.Role == FolderRole.Inbox).Sum(f => f.TotalMessages);
        int unread = folderInfos.Where(f => f.Role == FolderRole.Inbox).Sum(f => f.UnreadMessages);
        int drafts = folderInfos.Where(f => f.Role == FolderRole.Drafts).Sum(f => f.TotalMessages);
        int sent = folderInfos.Where(f => f.Role == FolderRole.Sent).Sum(f => f.TotalMessages);
        int trash = folderInfos.Where(f => f.Role == FolderRole.Trash).Sum(f => f.TotalMessages);
        int junk = folderInfos.Where(f => f.Role == FolderRole.Junk).Sum(f => f.TotalMessages);
        int archive = folderInfos.Where(f => f.Role == FolderRole.Archive).Sum(f => f.TotalMessages);

        if (total == 0 && archive > 0)
        {
            total = archive;
        }

        DateTimeOffset checkedAt = _timeProvider.GetUtcNow();
        await _accountStore.UpdateLastMailboxCountAsync(account.Id, total, unread, checkedAt, cancellationToken).ConfigureAwait(false);
        await _activityLog.AppendAsync(
            AppLocalization.Get("Mail_ActivitySource"),
            "get_mailbox_stats",
            AppLocalization.Format("Mail_StatsSummary", total, unread),
            account.Id,
            account.FriendlyLabel,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return new MailboxStats(account.Id, account.EmailAddress, total, inbox, unread, drafts, sent, trash, junk, archive, folderInfos, checkedAt);
    }

    public async Task<IReadOnlyList<FolderInfo>> ListFoldersAsync(string? accountSelector = null, CancellationToken cancellationToken = default)
    {
        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Read, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        List<FolderInfo> folderInfos = await CollectFolderStatusesAsync(client, cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
        return folderInfos;
    }

    public async Task<EmailSearchResult> SearchEmailsAsync(
        EmailSearchQuery query,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Read, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        int page = Math.Max(1, query.Page);
        int pageSize = Math.Clamp(query.PageSize, 1, 100);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IMailFolder folder = await ImapSessionHelper.ResolveFolderAsync(client, query.Folder, cancellationToken).ConfigureAwait(false);
        await folder.OpenAsync(FolderAccess.ReadOnly, cancellationToken).ConfigureAwait(false);

        SearchQuery searchQuery = ImapMessageMapper.BuildSearchQuery(query);
        IList<UniqueId> matchingUids = await folder.SearchAsync(searchQuery, cancellationToken).ConfigureAwait(false);
        UniqueId[] candidateUids = matchingUids.OrderByDescending(u => u.Id).ToArray();

        Dictionary<uint, bool>? attachmentCache = null;
        if (query.HasAttachments.HasValue && candidateUids.Length > 0)
        {
            (candidateUids, attachmentCache) = await FilterByAttachmentsBatchedAsync(
                folder,
                candidateUids,
                query.HasAttachments.Value,
                cancellationToken).ConfigureAwait(false);
        }

        int totalMatches = candidateUids.Length;
        long skipLong = (long)(page - 1) * pageSize;
        UniqueId[] pageUids = skipLong >= totalMatches
            ? []
            : candidateUids.Skip((int)skipLong).Take(pageSize).ToArray();

        List<EmailSummaryDto> summaries = [];
        if (pageUids.Length > 0)
        {
            MessageSummaryItems items = MessageSummaryItems.UniqueId
                | MessageSummaryItems.Envelope
                | MessageSummaryItems.Flags
                | MessageSummaryItems.InternalDate
                | MessageSummaryItems.Size;

            if (attachmentCache is null)
            {
                items |= MessageSummaryItems.BodyStructure;
            }

            IList<IMessageSummary> fetched = await folder.FetchAsync(pageUids, items, cancellationToken).ConfigureAwait(false);
            foreach (IMessageSummary summary in fetched.OrderByDescending(s => s.InternalDate ?? s.Date))
            {
                bool hasAtt = attachmentCache is not null && attachmentCache.TryGetValue(summary.UniqueId.Id, out bool cached)
                    ? cached
                    : summary.Attachments.Any();
                summaries.Add(ImapMessageMapper.MapSummary(folder.FullName, summary, hasAtt));
            }
        }

        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
        await _activityLog.AppendAsync(
            AppLocalization.Get("Mail_ActivitySource"),
            "search_emails",
            AppLocalization.Format("Mail_SearchSummary", folder.FullName, totalMatches),
            account.Id,
            account.FriendlyLabel,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return new EmailSearchResult(account.Id, account.EmailAddress, folder.FullName, totalMatches, page, pageSize, summaries);
    }

    public async Task<EmailDetailDto> GetEmailAsync(
        string folder,
        uint uid,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        if (uid == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(uid), AppLocalization.Get("Mail_InvalidUidErr"));
        }

        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Read, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IMailFolder mailFolder = await ImapSessionHelper.ResolveFolderAsync(client, folder, cancellationToken).ConfigureAwait(false);
        await mailFolder.OpenAsync(FolderAccess.ReadOnly, cancellationToken).ConfigureAwait(false);

        EmailDetailDto detail = await ImapMessageMapper.FetchEmailDetailAsync(mailFolder, new UniqueId(uid), cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        await _activityLog.AppendAsync(
            AppLocalization.Get("Mail_ActivitySource"),
            "get_email",
            AppLocalization.Format("Mail_ReadSummary", uid, mailFolder.FullName),
            account.Id,
            account.FriendlyLabel,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return detail;
    }

    public async Task<EmailThreadDto> GetThreadAsync(
        string folder,
        uint uid,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        if (uid == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(uid), AppLocalization.Get("Mail_InvalidUidErr"));
        }

        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Read, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IMailFolder mailFolder = await ImapSessionHelper.ResolveFolderAsync(client, folder, cancellationToken).ConfigureAwait(false);
        await mailFolder.OpenAsync(FolderAccess.ReadOnly, cancellationToken).ConfigureAwait(false);

        EmailDetailDto anchor = await ImapMessageMapper.FetchEmailDetailAsync(mailFolder, new UniqueId(uid), cancellationToken).ConfigureAwait(false);

        HashSet<string> relatedIds = new(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(anchor.MessageId))
        {
            relatedIds.Add(anchor.MessageId);
        }

        if (!string.IsNullOrWhiteSpace(anchor.InReplyTo))
        {
            relatedIds.Add(anchor.InReplyTo);
        }

        foreach (string reference in anchor.References)
        {
            relatedIds.Add(reference);
        }

        HashSet<uint> threadUids = [uid];
        SearchQuery? compoundQuery = null;
        foreach (string msgId in relatedIds.Take(12))
        {
            SearchQuery idQuery = SearchQuery.HeaderContains("Message-ID", msgId)
                .Or(SearchQuery.HeaderContains("In-Reply-To", msgId))
                .Or(SearchQuery.HeaderContains("References", msgId));
            compoundQuery = compoundQuery is null ? idQuery : compoundQuery.Or(idQuery);
        }

        if (compoundQuery is not null)
        {
            IList<UniqueId> found = await mailFolder.SearchAsync(compoundQuery, cancellationToken).ConfigureAwait(false);
            foreach (UniqueId foundUid in found.OrderByDescending(u => u.Id).Take(30))
            {
                threadUids.Add(foundUid.Id);
            }
        }

        List<EmailDetailDto> messages = [];
        foreach (uint threadUid in threadUids.OrderBy(id => id).Take(30))
        {
            messages.Add(threadUid == uid
                ? anchor
                : await ImapMessageMapper.FetchEmailDetailAsync(mailFolder, new UniqueId(threadUid), cancellationToken).ConfigureAwait(false));
        }

        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
        return new EmailThreadDto(account.EmailAddress, anchor.Subject, messages.OrderBy(m => m.DateUtc).ToArray());
    }

    public async Task<IReadOnlyList<AttachmentInfoDto>> ListAttachmentsAsync(
        string folder,
        uint uid,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        if (uid == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(uid), AppLocalization.Get("Mail_InvalidUidErr"));
        }

        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Read, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IMailFolder mailFolder = await ImapSessionHelper.ResolveFolderAsync(client, folder, cancellationToken).ConfigureAwait(false);
        await mailFolder.OpenAsync(FolderAccess.ReadOnly, cancellationToken).ConfigureAwait(false);

        IReadOnlyList<AttachmentInfoDto> list = await ImapMessageMapper
            .FetchAttachmentListAsync(mailFolder, new UniqueId(uid), cancellationToken)
            .ConfigureAwait(false);

        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
        return list;
    }

    public async Task<DownloadedAttachmentDto> DownloadAttachmentAsync(
        string folder,
        uint uid,
        string attachmentNameOrPartId,
        string? destinationDirectory = null,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attachmentNameOrPartId);
        if (uid == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(uid), AppLocalization.Get("Mail_InvalidUidErr"));
        }

        string safeBaseDir = AttachmentPathGuard.ResolveSafeSubdirectory(_paths.DefaultAttachmentsDirectory, destinationDirectory);

        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Read, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IMailFolder mailFolder = await ImapSessionHelper.ResolveFolderAsync(client, folder, cancellationToken).ConfigureAwait(false);
        await mailFolder.OpenAsync(FolderAccess.ReadOnly, cancellationToken).ConfigureAwait(false);

        UniqueId uniqueId = new(uid);
        IList<IMessageSummary> summaries = await mailFolder
            .FetchAsync([uniqueId], MessageSummaryItems.UniqueId | MessageSummaryItems.BodyStructure, cancellationToken)
            .ConfigureAwait(false);

        IMessageSummary summary = summaries.FirstOrDefault()
            ?? throw new InvalidOperationException(AppLocalization.Format("Mail_MessageNotFoundErr", uid, mailFolder.FullName));

        List<BodyPartBasic> parts = ImapMessageMapper.GetBodyStructureAttachments(summary);
        BodyPartBasic? selectedPart = ImapMessageMapper.FindBodyPartAttachment(parts, attachmentNameOrPartId);
        if (selectedPart is null)
        {
            throw new InvalidOperationException(AppLocalization.Format("Mail_AttachmentNotFound", attachmentNameOrPartId));
        }

        // Validar límite de 25 MB ANTES de descargar el adjunto por red a RAM
        long declaredSize = selectedPart.ContentDisposition?.Size is long dispSize && dispSize >= 0
            ? dispSize
            : selectedPart.Octets;
        string rawFileName = ImapMessageMapper.GetBodyPartFileName(selectedPart, parts.IndexOf(selectedPart) + 1);
        string safeTargetPath = AttachmentPathGuard.ResolveSafeDownloadPath(
            safeBaseDir,
            rawFileName,
            declaredSize,
            AttachmentPathGuard.DefaultMaxAttachmentBytes);

        using MimeEntity selectedEntity = await mailFolder.GetBodyPartAsync(uniqueId, selectedPart, cancellationToken).ConfigureAwait(false);
        long writtenBytes = await AttachmentStreamWriter.WriteWithLimitAsync(
            selectedEntity,
            safeTargetPath,
            AttachmentPathGuard.DefaultMaxAttachmentBytes,
            cancellationToken).ConfigureAwait(false);

        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        await _activityLog.AppendAsync(
            AppLocalization.Get("Mail_ActivitySource"),
            "download_attachment",
            AppLocalization.Format("Mail_DownloadSummary", Path.GetFileName(safeTargetPath), uid, writtenBytes),
            account.Id,
            account.FriendlyLabel,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return new DownloadedAttachmentDto(Path.GetFileName(safeTargetPath), safeTargetPath, selectedEntity.ContentType.MimeType, writtenBytes);
    }

    private static async Task<(UniqueId[] Filtered, Dictionary<uint, bool> Cache)> FilterByAttachmentsBatchedAsync(
        IMailFolder folder,
        UniqueId[] candidates,
        bool wantAttachments,
        CancellationToken cancellationToken)
    {
        UniqueId[] bounded = candidates.Length > MaxAttachmentFilterCandidates
            ? candidates[..MaxAttachmentFilterCandidates]
            : candidates;

        Dictionary<uint, bool> cache = new(bounded.Length);
        List<UniqueId> matched = [];

        for (int offset = 0; offset < bounded.Length; offset += AttachmentFilterBatchSize)
        {
            int count = Math.Min(AttachmentFilterBatchSize, bounded.Length - offset);
            UniqueId[] batch = bounded.AsSpan(offset, count).ToArray();
            IList<IMessageSummary> summaries = await folder
                .FetchAsync(batch, MessageSummaryItems.UniqueId | MessageSummaryItems.BodyStructure, cancellationToken)
                .ConfigureAwait(false);

            foreach (IMessageSummary s in summaries)
            {
                bool hasAtt = s.Attachments.Any();
                cache[s.UniqueId.Id] = hasAtt;
                if (hasAtt == wantAttachments)
                {
                    matched.Add(s.UniqueId);
                }
            }
        }

        return (matched.OrderByDescending(u => u.Id).ToArray(), cache);
    }

    private static async Task<List<FolderInfo>> CollectFolderStatusesAsync(ImapClient client, CancellationToken cancellationToken)
    {
        bool supportsListStatus = client.Capabilities.Contains(ImapCapability.ListStatus);
        List<IMailFolder> allFolders = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        if (client.PersonalNamespaces.Count > 0 && supportsListStatus)
        {
            IList<IMailFolder> listed = await client
                .GetFoldersAsync(client.PersonalNamespaces[0], StatusItems.Count | StatusItems.Unread, subscribedOnly: false, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            foreach (IMailFolder f in listed)
            {
                if (seen.Add(f.FullName))
                {
                    allFolders.Add(f);
                }
            }
        }
        else
        {
            allFolders.AddRange(await ImapSessionHelper.GetAllPersonalFoldersAsync(client, cancellationToken).ConfigureAwait(false));
            foreach (IMailFolder f in allFolders)
            {
                seen.Add(f.FullName);
            }
        }

        if (client.Inbox is not null && seen.Add(client.Inbox.FullName))
        {
            allFolders.Insert(0, client.Inbox);
        }

        List<FolderInfo> result = new(allFolders.Count);
        foreach (IMailFolder folder in allFolders)
        {
            bool canHold = ImapSessionHelper.CanHoldMessages(folder);
            int total = folder.Count;
            int unread = folder.Unread;

            if (canHold && (!supportsListStatus || ReferenceEquals(folder, client.Inbox)))
            {
                await folder.StatusAsync(StatusItems.Count | StatusItems.Unread, cancellationToken).ConfigureAwait(false);
                total = folder.Count;
                unread = folder.Unread;
            }

            FolderRole role = SpecialFolderResolver.Classify(folder.Attributes, folder.FullName, folder.Name);
            result.Add(new FolderInfo(folder.FullName, folder.Name, role, total, unread, canHold));
        }

        return result;
    }
}
