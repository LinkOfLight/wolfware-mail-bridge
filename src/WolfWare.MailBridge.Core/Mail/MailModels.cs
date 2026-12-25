namespace WolfWare.MailBridge.Core.Mail;

public enum FolderRole
{
    Inbox = 0,
    Sent = 1,
    Drafts = 2,
    Trash = 3,
    Junk = 4,
    Archive = 5,
    Custom = 6,
}

public sealed record FolderInfo(
    string FullName,
    string Name,
    FolderRole Role,
    int TotalMessages,
    int UnreadMessages,
    bool CanHoldMessages);

public sealed record MailboxStats(
    string AccountId,
    string AccountEmail,
    int TotalMessages,
    int InboxCount,
    int UnreadCount,
    int DraftsCount,
    int SentCount,
    int TrashCount,
    int JunkCount,
    int ArchiveCount,
    IReadOnlyList<FolderInfo> Folders,
    DateTimeOffset CheckedAtUtc);

public sealed record EmailSearchQuery(
    string? Folder = "INBOX",
    string? From = null,
    string? To = null,
    string? Subject = null,
    string? Text = null,
    DateTimeOffset? Since = null,
    DateTimeOffset? Before = null,
    bool? IsUnread = null,
    bool? IsFlagged = null,
    bool? HasAttachments = null,
    int Page = 1,
    int PageSize = 25);

public sealed record EmailSummaryDto(
    uint Uid,
    string Folder,
    string? MessageId,
    string Subject,
    string From,
    IReadOnlyList<string> To,
    DateTimeOffset DateUtc,
    bool IsRead,
    bool IsFlagged,
    bool IsDraft,
    bool HasAttachments,
    long SizeBytes);

public sealed record EmailSearchResult(
    string AccountId,
    string AccountEmail,
    string Folder,
    int TotalMatches,
    int Page,
    int PageSize,
    IReadOnlyList<EmailSummaryDto> Items);

public sealed record AttachmentInfoDto(
    string PartId,
    string FileName,
    string ContentType,
    long SizeBytes,
    bool IsInline);

public sealed record EmailDetailDto(
    uint Uid,
    string Folder,
    string? MessageId,
    string? InReplyTo,
    IReadOnlyList<string> References,
    string Subject,
    string From,
    IReadOnlyList<string> To,
    IReadOnlyList<string> Cc,
    DateTimeOffset DateUtc,
    bool IsRead,
    bool IsFlagged,
    bool IsDraft,
    string PlainTextBody,
    IReadOnlyList<AttachmentInfoDto> Attachments,
    IReadOnlyList<string>? Bcc = null);

public sealed record EmailThreadDto(
    string AccountEmail,
    string RootSubject,
    IReadOnlyList<EmailDetailDto> Messages);

public sealed record DownloadedAttachmentDto(
    string FileName,
    string SavedPath,
    string ContentType,
    long SizeBytes);

public sealed record ReadAttachmentResultDto(
    string FileName,
    string ContentType,
    long SizeBytes,
    AttachmentContentKind Kind,
    string? ExtractedText,
    bool WasTruncated,
    int? PageCount,
    byte[]? ImageBytes,
    string? ImageMimeType,
    string? Note);

public sealed record ContactEntryDto(
    string EmailAddress,
    string? DisplayName,
    int MessageCount,
    DateTimeOffset LastSeenUtc);

public sealed record ContactSearchResult(
    string AccountId,
    string AccountEmail,
    string? Query,
    int ScannedMessages,
    IReadOnlyList<ContactEntryDto> Contacts);

public sealed record DraftRequest(
    IReadOnlyList<string>? To,
    IReadOnlyList<string>? Cc,
    IReadOnlyList<string>? Bcc,
    string Subject,
    string TextBody,
    string? HtmlBody = null,
    IReadOnlyList<string>? AttachmentPaths = null,
    string? InReplyTo = null,
    IReadOnlyList<string>? References = null);

public sealed record DraftOperationResult(
    bool Succeeded,
    string Folder,
    uint? DraftUid,
    string Message);

public sealed record SendEmailRequest(
    IReadOnlyList<string> To,
    IReadOnlyList<string>? Cc,
    IReadOnlyList<string>? Bcc,
    string Subject,
    string TextBody,
    string? HtmlBody = null,
    IReadOnlyList<string>? AttachmentPaths = null,
    bool UserConfirmed = false);

public sealed record SendOperationResult(
    bool Succeeded,
    bool SavedAsDraftOnly,
    string? MessageId,
    uint? DraftUid,
    bool CopiedToSent,
    string? SentFolder,
    string Message);

public sealed record OperationSummaryResult(
    bool Succeeded,
    int AffectedCount,
    string Message);
