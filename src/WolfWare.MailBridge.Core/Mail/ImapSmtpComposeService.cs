using System.Globalization;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using MailKit.Search;
using MimeKit;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Mail;

public sealed class ImapSmtpComposeService : IMailComposeService
{
    private readonly ImapSessionHelper _session;
    private readonly IMailReadService _readService;
    private readonly ActivityLogStore _activityLog;
    private readonly AppDataPaths _paths;
    private readonly SendRateLimiter? _sendRateLimiter;

    public ImapSmtpComposeService(
        ImapSessionHelper session,
        IMailReadService readService,
        ActivityLogStore activityLog,
        AppDataPaths paths,
        SendRateLimiter? sendRateLimiter = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _readService = readService ?? throw new ArgumentNullException(nameof(readService));
        _activityLog = activityLog ?? throw new ArgumentNullException(nameof(activityLog));
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _sendRateLimiter = sendRateLimiter;
    }

    public async Task<DraftOperationResult> CreateDraftAsync(
        DraftRequest request,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Draft, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using MimeMessage message = MimeMessageBuilder.BuildMessage(
            account,
            request,
            _paths.RootDirectory,
            _session.ResolveAllowedOutgoingAttachmentsDirectory());
        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);

        IMailFolder drafts = await ResolveOrCreateRoleFolderAsync(client, FolderRole.Drafts, "Drafts", cancellationToken).ConfigureAwait(false);
        UniqueId? appendedUid = await drafts.AppendAsync(message, MessageFlags.Draft | MessageFlags.Seen, cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        string summary = AppLocalization.Format("Mail_DraftSavedSummary", drafts.FullName, request.Subject);
        await _activityLog.AppendAsync(_session.ActivitySourceLabel, "create_draft", summary, account.Id, account.FriendlyLabel, cancellationToken: cancellationToken).ConfigureAwait(false);

        return new DraftOperationResult(true, drafts.FullName, appendedUid?.Id, summary);
    }

    public async Task<DraftOperationResult> UpdateDraftAsync(
        uint existingDraftUid,
        DraftRequest request,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (existingDraftUid == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(existingDraftUid), AppLocalization.Get("Mail_InvalidUidErr"));
        }

        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.Draft, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        using MimeMessage message = MimeMessageBuilder.BuildMessage(
            account,
            request,
            _paths.RootDirectory,
            _session.ResolveAllowedOutgoingAttachmentsDirectory());
        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);

        IMailFolder drafts = await ResolveOrCreateRoleFolderAsync(client, FolderRole.Drafts, "Drafts", cancellationToken).ConfigureAwait(false);
        await drafts.OpenAsync(FolderAccess.ReadWrite, cancellationToken).ConfigureAwait(false);

        // Verificar existencia y flag \Draft antes de expungar (evita destrucción accidental de mensajes no-borrador)
        UniqueId oldUid = new(existingDraftUid);
        IList<IMessageSummary> existingFlags = await drafts
            .FetchAsync([oldUid], MessageSummaryItems.UniqueId | MessageSummaryItems.Flags, cancellationToken)
            .ConfigureAwait(false);

        IMessageSummary? targetDraft = existingFlags.FirstOrDefault();
        if (targetDraft is null || !(targetDraft.Flags?.HasFlag(MessageFlags.Draft) ?? false))
        {
            throw new InvalidOperationException(AppLocalization.Format("Mail_DraftNotFoundErr", existingDraftUid, drafts.FullName));
        }

        UniqueId? newUid = await drafts.AppendAsync(message, MessageFlags.Draft | MessageFlags.Seen, cancellationToken).ConfigureAwait(false);
        await drafts.AddFlagsAsync(oldUid, MessageFlags.Deleted, silent: true, cancellationToken).ConfigureAwait(false);
        await drafts.ExpungeAsync([oldUid], cancellationToken).ConfigureAwait(false);

        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        string summary = AppLocalization.Format("Mail_DraftUpdatedSummary", existingDraftUid, drafts.FullName);
        await _activityLog.AppendAsync(_session.ActivitySourceLabel, "update_draft", summary, account.Id, account.FriendlyLabel, cancellationToken: cancellationToken).ConfigureAwait(false);

        return new DraftOperationResult(true, drafts.FullName, newUid?.Id, summary);
    }

    public async Task<OperationSummaryResult> DeleteDraftAsync(
        uint draftUid,
        bool userConfirmed = false,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        if (draftUid == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(draftUid), AppLocalization.Get("Mail_InvalidUidErr"));
        }

        (MailAccount account, string password) = await _session
            .ResolveAndAuthorizeAsync(accountSelector, MailOperationKind.DeleteDraft, userConfirmed, cancellationToken)
            .ConfigureAwait(false);

        using ImapClient client = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<IMailFolder> allFolders = await ImapSessionHelper.GetAllPersonalFoldersAsync(client, cancellationToken).ConfigureAwait(false);
        IMailFolder drafts = ImapSessionHelper.FindFolderByRole(client, allFolders, FolderRole.Drafts)
            ?? throw new InvalidOperationException(AppLocalization.Get("Mail_NoDraftsFolderErr"));

        await drafts.OpenAsync(FolderAccess.ReadWrite, cancellationToken).ConfigureAwait(false);
        UniqueId uid = new(draftUid);
        await drafts.AddFlagsAsync(uid, MessageFlags.Deleted, silent: true, cancellationToken).ConfigureAwait(false);
        await drafts.ExpungeAsync([uid], cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);

        string summary = AppLocalization.Format("Mail_DraftDeletedSummary", draftUid, drafts.FullName);
        await _activityLog.AppendAsync(_session.ActivitySourceLabel, "delete_draft", summary, account.Id, account.FriendlyLabel, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new OperationSummaryResult(true, 1, summary);
    }

    public async Task<SendOperationResult> SendEmailAsync(
        SendEmailRequest request,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.To is null || request.To.Count == 0)
        {
            throw new ArgumentException(AppLocalization.Get("Mail_NoToRecipientErr"), nameof(request));
        }

        bool hasAttachments = request.AttachmentPaths is { Count: > 0 };
        (MailAccount account, string password, PermissionDecision decision) = await _session
            .ResolveWithDecisionAsync(
                accountSelector,
                MailOperationKind.Send,
                request.UserConfirmed,
                hasAttachments,
                cancellationToken)
            .ConfigureAwait(false);

        DraftRequest draftPayload = new(
            request.To,
            request.Cc,
            request.Bcc,
            request.Subject,
            request.TextBody,
            request.HtmlBody,
            request.AttachmentPaths);

        return await ExecuteSendForResolvedAccountAsync(account, password, decision, draftPayload, "send_email", cancellationToken).ConfigureAwait(false);
    }

    public async Task<SendOperationResult> ReplyEmailAsync(
        string folder,
        uint uid,
        string textBody,
        string? htmlBody = null,
        bool replyAll = false,
        IReadOnlyList<string>? attachmentPaths = null,
        bool userConfirmed = false,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(textBody);

        // Autorizar y fijar account.Id ANTES de leer IMAP (evita side-effects en ReadOnly y TOCTOU multicuenta)
        bool hasAttachments = attachmentPaths is { Count: > 0 };
        (MailAccount account, string password, PermissionDecision decision) = await _session
            .ResolveWithDecisionAsync(
                accountSelector,
                MailOperationKind.Send,
                userConfirmed,
                hasAttachments,
                cancellationToken)
            .ConfigureAwait(false);

        EmailDetailDto original = await _readService.GetEmailAsync(folder, uid, account.Id, cancellationToken: cancellationToken).ConfigureAwait(false);
        DraftRequest replyDraft = MimeMessageBuilder.BuildReplyRequest(account, original, textBody, htmlBody, replyAll, attachmentPaths);
        return await ExecuteSendForResolvedAccountAsync(account, password, decision, replyDraft, "reply_email", cancellationToken).ConfigureAwait(false);
    }

    public async Task<SendOperationResult> ForwardEmailAsync(
        string folder,
        uint uid,
        IReadOnlyList<string> recipients,
        IReadOnlyList<string>? cc = null,
        IReadOnlyList<string>? bcc = null,
        string? note = null,
        IReadOnlyList<string>? attachmentPaths = null,
        bool userConfirmed = false,
        string? accountSelector = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recipients);
        if (recipients.Count == 0)
        {
            throw new ArgumentException(AppLocalization.Get("Mail_NoForwardRecipientErr"), nameof(recipients));
        }

        bool hasAttachments = attachmentPaths is { Count: > 0 };
        (MailAccount account, string password, PermissionDecision decision) = await _session
            .ResolveWithDecisionAsync(
                accountSelector,
                MailOperationKind.Send,
                userConfirmed,
                hasAttachments,
                cancellationToken)
            .ConfigureAwait(false);

        EmailDetailDto original = await _readService.GetEmailAsync(folder, uid, account.Id, cancellationToken: cancellationToken).ConfigureAwait(false);
        DraftRequest forwardDraft = MimeMessageBuilder.BuildForwardRequest(original, recipients, cc, bcc, note, attachmentPaths);
        return await ExecuteSendForResolvedAccountAsync(account, password, decision, forwardDraft, "forward_email", cancellationToken).ConfigureAwait(false);
    }

    private async Task<SendOperationResult> ExecuteSendForResolvedAccountAsync(
        MailAccount account,
        string password,
        PermissionDecision decision,
        DraftRequest draftPayload,
        string actionName,
        CancellationToken cancellationToken)
    {
        if (draftPayload.To is null || draftPayload.To.Count == 0)
        {
            throw new ArgumentException(AppLocalization.Get("Mail_NoToRecipientErr"), nameof(draftPayload));
        }

        if (decision.Outcome == PermissionOutcome.CreateDraftInsteadOfSend)
        {
            DraftOperationResult draft = await CreateDraftAsync(draftPayload, account.Id, cancellationToken).ConfigureAwait(false);
            string uidLabel = draft.DraftUid?.ToString(CultureInfo.InvariantCulture) ?? "N/A";
            return new SendOperationResult(
                Succeeded: true,
                SavedAsDraftOnly: true,
                MessageId: null,
                DraftUid: draft.DraftUid,
                CopiedToSent: false,
                SentFolder: draft.Folder,
                Message: AppLocalization.Format("Mail_SentSavedAsDraft", decision.Reason ?? string.Empty, draft.Folder, uidLabel));
        }

        Guid acquiredSlot = Guid.Empty;
        if (_session.ExecutionOrigin == MailExecutionOrigin.McpAi && _sendRateLimiter is not null)
        {
            PermissionDecision rateDecision = _sendRateLimiter.TryAcquireSlot(
                account.Id,
                account.EffectivePermissions.EffectiveMaxAutonomousSendsPerHour,
                out acquiredSlot);
            if (!rateDecision.IsAllowed)
            {
                await _activityLog.AppendAsync(
                    _session.ActivitySourceLabel,
                    actionName,
                    rateDecision.Reason ?? AppLocalization.Get("Mail_PermissionDeniedFallback"),
                    account.Id,
                    account.FriendlyLabel,
                    succeeded: false,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                throw new MailPermissionException(rateDecision);
            }
        }

        bool smtpSendAttempted = false;
        MimeMessage message;
        try
        {
            message = MimeMessageBuilder.BuildMessage(
                account,
                draftPayload,
                _paths.RootDirectory,
                _session.ResolveAllowedOutgoingAttachmentsDirectory());
        }
        catch
        {
            _sendRateLimiter?.ReleaseSlot(account.Id, acquiredSlot);
            throw;
        }

        using (message)
        {
            try
            {
                using SmtpClient smtp = await ImapSessionHelper.ConnectSmtpAsync(account, password, cancellationToken).ConfigureAwait(false);
                SmtpSendRequest sendRequest = new(message);
                smtpSendAttempted = true;
                await smtp.SendAsync(sendRequest, cancellationToken).ConfigureAwait(false);
                await smtp.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                if (!smtpSendAttempted)
                {
                    _sendRateLimiter?.ReleaseSlot(account.Id, acquiredSlot);
                }

                throw;
            }

            (bool copied, string? sentFolder) = await AppendToSentIfMissingAsync(account, password, message, cancellationToken).ConfigureAwait(false);

            string subjectLabel = message.Subject ?? AppLocalization.Get("Mail_NoSubject");
            string summary = copied && sentFolder is not null
                ? AppLocalization.Format("Mail_SentAndArchived", subjectLabel, sentFolder)
                : AppLocalization.Format("Mail_SentOnly", subjectLabel);

            await _activityLog.AppendAsync(_session.ActivitySourceLabel, actionName, summary, account.Id, account.FriendlyLabel, cancellationToken: cancellationToken).ConfigureAwait(false);

            return new SendOperationResult(
                Succeeded: true,
                SavedAsDraftOnly: false,
                MessageId: message.MessageId,
                DraftUid: null,
                CopiedToSent: copied,
                SentFolder: sentFolder,
                Message: summary);
        }
    }

    private static async Task<(bool Copied, string? SentFolder)> AppendToSentIfMissingAsync(
        MailAccount account,
        string password,
        MimeMessage message,
        CancellationToken cancellationToken)
    {
        try
        {
            using ImapClient imap = await ImapSessionHelper.ConnectImapAsync(account, password, cancellationToken).ConfigureAwait(false);
            IMailFolder sent = await ResolveOrCreateRoleFolderAsync(imap, FolderRole.Sent, "Sent", cancellationToken).ConfigureAwait(false);

            bool alreadyPresent = false;
            if (!string.IsNullOrWhiteSpace(message.MessageId))
            {
                await sent.OpenAsync(FolderAccess.ReadOnly, cancellationToken).ConfigureAwait(false);
                SearchQuery dedupQuery = SearchQuery
                    .DeliveredAfter(DateTime.UtcNow.AddDays(-2))
                    .And(SearchQuery.HeaderContains("Message-ID", message.MessageId));
                IList<UniqueId> existing = await sent.SearchAsync(dedupQuery, cancellationToken).ConfigureAwait(false);
                alreadyPresent = existing.Count > 0;
            }

            if (!alreadyPresent)
            {
                await sent.AppendAsync(message, MessageFlags.Seen, cancellationToken).ConfigureAwait(false);
            }

            await imap.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
            return (true, sent.FullName);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return (false, null);
        }
    }

    private static async Task<IMailFolder> ResolveOrCreateRoleFolderAsync(
        ImapClient client,
        FolderRole role,
        string fallbackName,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<IMailFolder> allFolders = await ImapSessionHelper.GetAllPersonalFoldersAsync(client, cancellationToken).ConfigureAwait(false);
        IMailFolder? found = ImapSessionHelper.FindFolderByRole(client, allFolders, role);
        if (found is not null)
        {
            return found;
        }

        IMailFolder root = ImapSessionHelper.GetPersonalRootFolder(client);
        IMailFolder? created = await root.CreateAsync(fallbackName, isMessageFolder: true, cancellationToken).ConfigureAwait(false);
        if (created is null)
        {
            throw new InvalidOperationException(AppLocalization.Format("Mail_CreateFolderErr", fallbackName));
        }

        await created.SubscribeAsync(cancellationToken).ConfigureAwait(false);
        return created;
    }
}
