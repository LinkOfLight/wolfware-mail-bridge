using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Mail;

namespace WolfWare.MailBridge.App.ViewModels;

public sealed partial class FolderStatItem : ObservableObject
{
    public FolderStatItem(string name, int totalMessages, int unreadMessages)
    {
        Name = name;
        TotalMessages = totalMessages;
        UnreadMessages = unreadMessages;
    }

    public string Name { get; }

    public int TotalMessages { get; }

    public int UnreadMessages { get; }

    public string CountSummary => UnreadMessages > 0
        ? AppLocalization.Format("Accounts_FolderSummaryUnread", TotalMessages, UnreadMessages)
        : AppLocalization.Format("Accounts_FolderSummary", TotalMessages);

    public void RefreshLocalized() => OnPropertyChanged(nameof(CountSummary));
}

public sealed partial class AccountCardItem : ObservableObject
{
    private MailboxStats? _lastLiveStats;

    public AccountCardItem(MailAccount account, UiText text)
    {
        Account = account ?? throw new ArgumentNullException(nameof(account));
        Text = text ?? throw new ArgumentNullException(nameof(text));
        ApplyAccountMetadata(account);
    }

    public UiText Text { get; }

    public MailAccount Account { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RefreshAccessibleName))]
    [NotifyPropertyChangedFor(nameof(OpenWebmailAccessibleName))]
    [NotifyPropertyChangedFor(nameof(EditAccessibleName))]
    [NotifyPropertyChangedFor(nameof(MoreActionsAccessibleName))]
    public partial string HeaderTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Subtitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusBadgeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PermissionsBadgeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TogglePauseLabel { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpenWebmail))]
    public partial bool HasWebmailUrl { get; set; }

    [ObservableProperty]
    public partial bool IsDefault { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyPropertyChangedFor(nameof(CanOpenWebmail))]
    public partial bool IsBusy { get; set; }

    public bool IsNotBusy => !IsBusy;

    public bool CanOpenWebmail => HasWebmailUrl && !IsBusy;

    public string RefreshAccessibleName => AppLocalization.Format("Accounts_RefreshAccountA11y", HeaderTitle);

    public string OpenWebmailAccessibleName => AppLocalization.Format("Accounts_OpenWebmailA11y", HeaderTitle);

    public string EditAccessibleName => AppLocalization.Format("Accounts_EditAccountA11y", HeaderTitle);

    public string MoreActionsAccessibleName => AppLocalization.Format("Accounts_MoreActionsA11y", HeaderTitle);

    [ObservableProperty]
    public partial string TotalMessagesText { get; set; } = "—";

    [ObservableProperty]
    public partial string InboxCountText { get; set; } = "—";

    [ObservableProperty]
    public partial string UnreadCountText { get; set; } = "—";

    [ObservableProperty]
    public partial string DraftsCountText { get; set; } = "—";

    [ObservableProperty]
    public partial string SentCountText { get; set; } = "—";

    [ObservableProperty]
    public partial string TrashCountText { get; set; } = "—";

    [ObservableProperty]
    public partial string JunkCountText { get; set; } = "—";

    [ObservableProperty]
    public partial string LastCheckedText { get; set; } = string.Empty;

    public ObservableCollection<FolderStatItem> CustomFolders { get; } = [];

    public Visibility HasCustomFoldersVisibility =>
        CustomFolders.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public void ApplyAccountMetadata(MailAccount account)
    {
        Account = account;
        HeaderTitle = string.IsNullOrWhiteSpace(account.DisplayName) ? account.EmailAddress : account.DisplayName;
        Subtitle = string.IsNullOrWhiteSpace(account.DisplayName)
            ? $"{account.Imap.Host} · {account.Smtp.Host}"
            : $"{account.EmailAddress} · {account.Imap.Host}";
        IsDefault = account.IsDefault;
        HasWebmailUrl = !string.IsNullOrWhiteSpace(account.WebmailUrl);
        TogglePauseLabel = AppLocalization.Get(account.IsEnabled ? "Accounts_PauseAction" : "Accounts_ResumeAction");

        StatusBadgeText = (account.IsEnabled, account.IsDefault) switch
        {
            (false, _) => AppLocalization.Get("Accounts_BadgePaused"),
            (true, true) => AppLocalization.Get("Accounts_BadgeDefault"),
            (true, false) => AppLocalization.Get("Accounts_BadgeActive"),
        };

        PermissionsBadgeText = account.EffectivePermissions.Level switch
        {
            AccountPermissionLevel.ReadOnly => AppLocalization.Get("Accounts_PermReadOnly"),
            AccountPermissionLevel.ReadAndDrafts => AppLocalization.Get("Accounts_PermReadDrafts"),
            AccountPermissionLevel.FullAccess => account.EffectivePermissions.RequireConfirmationBeforeSendOrDelete
                ? AppLocalization.Get("Accounts_PermFullSafe")
                : AppLocalization.Get("Accounts_PermFullAuto"),
            _ => AppLocalization.Get("Accounts_PermFullSafe"),
        };

        if (_lastLiveStats is not null)
        {
            ApplyLiveStats(_lastLiveStats);
        }
        else
        {
            if (account.LastKnownTotalMessages is int lastTotal && account.LastKnownUnreadMessages is int lastUnread)
            {
                TotalMessagesText = lastTotal.ToString("N0", AppLocalization.CurrentCulture);
                UnreadCountText = lastUnread.ToString("N0", AppLocalization.CurrentCulture);
            }

            LastCheckedText = account.LastCheckedAtUtc is DateTimeOffset checkedAt
                ? AppLocalization.Format("Accounts_LastChecked", checkedAt.ToLocalTime())
                : AppLocalization.Get("Accounts_NeverChecked");
        }

        NotifyAccessibleNames();
    }

    public void ApplyLiveStats(MailboxStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        _lastLiveStats = stats;
        TotalMessagesText = stats.TotalMessages.ToString("N0", AppLocalization.CurrentCulture);
        InboxCountText = stats.InboxCount.ToString("N0", AppLocalization.CurrentCulture);
        UnreadCountText = stats.UnreadCount.ToString("N0", AppLocalization.CurrentCulture);
        DraftsCountText = stats.DraftsCount.ToString("N0", AppLocalization.CurrentCulture);
        SentCountText = stats.SentCount.ToString("N0", AppLocalization.CurrentCulture);
        TrashCountText = stats.TrashCount.ToString("N0", AppLocalization.CurrentCulture);
        JunkCountText = stats.JunkCount.ToString("N0", AppLocalization.CurrentCulture);
        LastCheckedText = AppLocalization.Format("Accounts_LastCheckedLive", stats.CheckedAtUtc.ToLocalTime());

        CustomFolders.Clear();
        foreach (FolderInfo folder in stats.Folders.Where(f => f.Role == FolderRole.Custom && f.CanHoldMessages))
        {
            CustomFolders.Add(new FolderStatItem(folder.FullName, folder.TotalMessages, folder.UnreadMessages));
        }

        OnPropertyChanged(nameof(HasCustomFoldersVisibility));
    }

    public void RefreshLocalized()
    {
        ApplyAccountMetadata(Account);
        foreach (FolderStatItem folder in CustomFolders)
        {
            folder.RefreshLocalized();
        }
    }

    private void NotifyAccessibleNames()
    {
        OnPropertyChanged(nameof(RefreshAccessibleName));
        OnPropertyChanged(nameof(OpenWebmailAccessibleName));
        OnPropertyChanged(nameof(EditAccessibleName));
        OnPropertyChanged(nameof(MoreActionsAccessibleName));
    }
}
