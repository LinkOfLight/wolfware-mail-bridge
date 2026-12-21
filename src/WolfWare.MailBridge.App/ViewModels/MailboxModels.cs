using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Mail;

namespace WolfWare.MailBridge.App.ViewModels;

public sealed record MailboxFolderOption(string FullName, string DisplayLabel, FolderRole Role)
{
    public static MailboxFolderOption FromFolderInfo(FolderInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        string roleTag = info.Role switch
        {
            FolderRole.Inbox => AppLocalization.Get("Accounts_StatInbox"),
            FolderRole.Drafts => AppLocalization.Get("Accounts_StatDrafts"),
            FolderRole.Sent => AppLocalization.Get("Accounts_StatSent"),
            FolderRole.Trash => AppLocalization.Get("Accounts_StatTrash"),
            FolderRole.Junk => AppLocalization.Get("Accounts_StatJunk"),
            FolderRole.Archive => AppLocalization.Get("Mailbox_FolderArchive"),
            _ => info.Name,
        };

        string label = info.UnreadMessages > 0
            ? AppLocalization.Format("Mailbox_FolderOptionUnread", roleTag, info.TotalMessages, info.UnreadMessages)
            : AppLocalization.Format("Mailbox_FolderOption", roleTag, info.TotalMessages);

        return new MailboxFolderOption(info.FullName, label, info.Role);
    }
}

public sealed record MailboxMessageItem(
    uint Uid,
    string Folder,
    string Subject,
    string From,
    string DateLabel,
    bool IsRead,
    bool IsDraft,
    bool HasAttachments,
    string StatusTag)
{
    public static MailboxMessageItem FromSummary(EmailSummaryDto item)
    {
        ArgumentNullException.ThrowIfNull(item);
        string tag = item.IsDraft
            ? AppLocalization.Get("Mailbox_TagDraft")
            : AppLocalization.Get(item.IsRead ? "Mailbox_TagRead" : "Mailbox_TagUnread");
        if (item.HasAttachments)
        {
            tag = AppLocalization.Format("Mailbox_TagAttachment", tag);
        }

        string dateLabel = item.DateUtc.ToLocalTime().ToString("dd/MM HH:mm", AppLocalization.CurrentCulture);
        return new MailboxMessageItem(
            item.Uid,
            item.Folder,
            item.Subject,
            item.From,
            dateLabel,
            item.IsRead,
            item.IsDraft,
            item.HasAttachments,
            tag);
    }
}

public sealed record MailboxAttachmentItem(AttachmentInfoDto Attachment, UiText Text);
