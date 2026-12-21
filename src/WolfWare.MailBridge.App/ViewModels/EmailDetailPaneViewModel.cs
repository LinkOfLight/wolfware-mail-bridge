using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Mail;

namespace WolfWare.MailBridge.App.ViewModels;

public sealed partial class EmailDetailPaneViewModel : ObservableObject, IDisposable
{
    private readonly UiText _text;
    private bool _disposed;

    public EmailDetailPaneViewModel(UiText text)
    {
        _text = text ?? throw new ArgumentNullException(nameof(text));
        ToggleReadLabel = AppLocalization.Get("Mailbox_MarkUnread");

        AppLocalization.LanguageChanged += OnLanguageChanged;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        AppLocalization.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (SelectedEmail is not null)
        {
            ToggleReadLabel = AppLocalization.Get(SelectedEmail.IsRead ? "Mailbox_MarkUnread" : "Mailbox_MarkRead");
            Date = SelectedEmail.DateUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", AppLocalization.CurrentCulture);
        }
        else
        {
            ToggleReadLabel = AppLocalization.Get("Mailbox_MarkUnread");
        }
    }

    public EmailDetailDto? SelectedEmail { get; private set; }

    public ObservableCollection<MailboxAttachmentItem> Attachments { get; } = [];

    [ObservableProperty]
    public partial bool HasSelectedEmail { get; set; }

    [ObservableProperty]
    public partial string Subject { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string From { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string To { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Cc { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Date { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Body { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ToggleReadLabel { get; set; } = string.Empty;

    public Visibility AttachmentsSectionVisibility =>
        Attachments.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public void Load(EmailDetailDto detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        SelectedEmail = detail;
        HasSelectedEmail = true;
        Subject = detail.Subject;
        From = detail.From;
        To = detail.To.Count > 0 ? string.Join(", ", detail.To) : "—";
        Cc = detail.Cc.Count > 0 ? string.Join(", ", detail.Cc) : "—";
        Date = detail.DateUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", AppLocalization.CurrentCulture);
        Body = detail.PlainTextBody;
        ToggleReadLabel = AppLocalization.Get(detail.IsRead ? "Mailbox_MarkUnread" : "Mailbox_MarkRead");

        Attachments.Clear();
        foreach (AttachmentInfoDto att in detail.Attachments)
        {
            Attachments.Add(new MailboxAttachmentItem(att, _text));
        }

        OnPropertyChanged(nameof(AttachmentsSectionVisibility));
    }

    public void UpdateReadState(bool isRead)
    {
        if (SelectedEmail is null)
        {
            return;
        }

        SelectedEmail = SelectedEmail with { IsRead = isRead };
        ToggleReadLabel = AppLocalization.Get(isRead ? "Mailbox_MarkUnread" : "Mailbox_MarkRead");
    }

    public void Clear()
    {
        SelectedEmail = null;
        HasSelectedEmail = false;
        Subject = string.Empty;
        From = string.Empty;
        To = string.Empty;
        Cc = string.Empty;
        Date = string.Empty;
        Body = string.Empty;
        Attachments.Clear();
        OnPropertyChanged(nameof(AttachmentsSectionVisibility));
    }
}
