namespace WolfWare.MailBridge.Core.Mail;

public interface IMailReadService
{
    Task<MailboxStats> GetMailboxStatsAsync(string? accountSelector = null, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FolderInfo>> ListFoldersAsync(string? accountSelector = null, CancellationToken cancellationToken = default);

    Task<EmailSearchResult> SearchEmailsAsync(EmailSearchQuery query, string? accountSelector = null, CancellationToken cancellationToken = default);

    Task<EmailDetailDto> GetEmailAsync(
        string folder,
        uint uid,
        string? accountSelector = null,
        int? maxChars = null,
        CancellationToken cancellationToken = default);

    Task<EmailThreadDto> GetThreadAsync(
        string folder,
        uint uid,
        string? accountSelector = null,
        int? maxMessages = null,
        int? maxCharsPerMessage = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AttachmentInfoDto>> ListAttachmentsAsync(string folder, uint uid, string? accountSelector = null, CancellationToken cancellationToken = default);

    Task<ReadAttachmentResultDto> ReadAttachmentAsync(
        string folder,
        uint uid,
        string attachmentNameOrPartId,
        int? maxChars = null,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<DownloadedAttachmentDto> DownloadAttachmentAsync(
        string folder,
        uint uid,
        string attachmentNameOrPartId,
        string? destinationDirectory = null,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<ContactSearchResult> SearchContactsAsync(
        string? query = null,
        int limit = 25,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);
}

public interface IMailOrganizeService
{
    Task<OperationSummaryResult> MarkEmailsAsync(
        string folder,
        IReadOnlyList<uint> uids,
        bool? isRead = null,
        bool? isFlagged = null,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<OperationSummaryResult> MoveEmailsAsync(
        string sourceFolder,
        string destinationFolder,
        IReadOnlyList<uint> uids,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<OperationSummaryResult> CopyEmailsAsync(
        string sourceFolder,
        string destinationFolder,
        IReadOnlyList<uint> uids,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<OperationSummaryResult> CreateFolderAsync(
        string folderName,
        string? parentFolder = null,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<OperationSummaryResult> RenameFolderAsync(
        string currentFolder,
        string newName,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<OperationSummaryResult> DeleteFolderAsync(
        string folderName,
        bool userConfirmed = false,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<OperationSummaryResult> TrashEmailsAsync(
        string sourceFolder,
        IReadOnlyList<uint> uids,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<OperationSummaryResult> DeleteEmailsPermanentlyAsync(
        string folder,
        IReadOnlyList<uint> uids,
        bool userConfirmed = false,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);
}

public interface IMailComposeService
{
    Task<DraftOperationResult> CreateDraftAsync(
        DraftRequest request,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<DraftOperationResult> UpdateDraftAsync(
        uint existingDraftUid,
        DraftRequest request,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<OperationSummaryResult> DeleteDraftAsync(
        uint draftUid,
        bool userConfirmed = false,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<SendOperationResult> SendEmailAsync(
        SendEmailRequest request,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<SendOperationResult> ReplyEmailAsync(
        string folder,
        uint uid,
        string textBody,
        string? htmlBody = null,
        bool replyAll = false,
        IReadOnlyList<string>? attachmentPaths = null,
        bool userConfirmed = false,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);

    Task<SendOperationResult> ForwardEmailAsync(
        string folder,
        uint uid,
        IReadOnlyList<string> recipients,
        IReadOnlyList<string>? cc = null,
        IReadOnlyList<string>? bcc = null,
        string? note = null,
        IReadOnlyList<string>? attachmentPaths = null,
        bool userConfirmed = false,
        string? accountSelector = null,
        CancellationToken cancellationToken = default);
}
