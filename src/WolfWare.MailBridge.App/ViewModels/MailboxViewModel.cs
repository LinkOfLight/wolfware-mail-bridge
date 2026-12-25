using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Mail;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.App.ViewModels;

public sealed partial class MailboxViewModel : ObservableObject, IDisposable
{
    private const int DefaultPageSize = 25;

    private readonly AccountStore _accountStore;
    private readonly IMailReadService _readService;
    private readonly IMailOrganizeService _organizeService;
    private readonly MailboxLoadCoordinator _loadCoordinator = new();

    private FolderInfo[] _lastFolderInfos = [];
    private IReadOnlyList<EmailSummaryDto> _lastSummaries = [];
    private bool _disposed;

    public MailboxViewModel(
        AccountStore accountStore,
        IMailReadService readService,
        IMailOrganizeService organizeService,
        EmailDetailPaneViewModel detailPane,
        DraftEditorViewModel draftEditor)
    {
        _accountStore = accountStore ?? throw new ArgumentNullException(nameof(accountStore));
        _readService = readService ?? throw new ArgumentNullException(nameof(readService));
        _organizeService = organizeService ?? throw new ArgumentNullException(nameof(organizeService));
        DetailPane = detailPane ?? throw new ArgumentNullException(nameof(detailPane));
        DraftEditor = draftEditor ?? throw new ArgumentNullException(nameof(draftEditor));

        PageSummaryText = AppLocalization.Get("Mailbox_InitialSummary");
        AppLocalization.LanguageChanged += OnLanguageChanged;
    }

    public EmailDetailPaneViewModel DetailPane { get; }
    public DraftEditorViewModel DraftEditor { get; }
    public ObservableCollection<MailAccount> Accounts { get; } = [];
    public ObservableCollection<MailboxFolderOption> Folders { get; } = [];
    public ObservableCollection<MailboxMessageItem> Messages { get; } = [];

    [ObservableProperty] public partial MailAccount? SelectedAccount { get; set; }
    [ObservableProperty] public partial MailboxFolderOption? SelectedFolder { get; set; }
    [ObservableProperty] public partial string SearchText { get; set; } = string.Empty;
    [ObservableProperty] public partial int CurrentPage { get; set; } = 1;
    [ObservableProperty] public partial int TotalMatches { get; set; }
    [ObservableProperty] public partial string PageSummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoToPreviousPage))]
    public partial bool HasPreviousPage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoToNextPage))]
    public partial bool HasNextPage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyPropertyChangedFor(nameof(CanGoToPreviousPage))]
    [NotifyPropertyChangedFor(nameof(CanGoToNextPage))]
    public partial bool IsBusy { get; set; }

    public bool IsNotBusy => !IsBusy;
    public bool CanGoToPreviousPage => HasPreviousPage && !IsBusy;
    public bool CanGoToNextPage => HasNextPage && !IsBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAccountsVisibility))]
    public partial bool HasNoAccounts { get; set; } = true;

    public Visibility HasAccountsVisibility => HasNoAccounts ? Visibility.Collapsed : Visibility.Visible;

    [ObservableProperty] public partial bool IsStatusOpen { get; set; }
    [ObservableProperty] public partial string StatusTitle { get; set; } = string.Empty;
    [ObservableProperty] public partial string StatusMessage { get; set; } = string.Empty;
    [ObservableProperty] public partial InfoBarSeverity StatusSeverity { get; set; } = InfoBarSeverity.Informational;

    public Visibility EmptyDetailVisibility =>
        !DraftEditor.IsActive && !DetailPane.HasSelectedEmail ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ReadPaneVisibility =>
        !DraftEditor.IsActive && DetailPane.HasSelectedEmail ? Visibility.Visible : Visibility.Collapsed;

    public Visibility DraftEditorVisibility =>
        DraftEditor.IsActive ? Visibility.Visible : Visibility.Collapsed;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        AppLocalization.LanguageChanged -= OnLanguageChanged;
        _loadCoordinator.Dispose();
    }

    public async Task InitializeAsync()
    {
        try
        {
            string? previousAccountId = SelectedAccount?.Id;
            IReadOnlyList<MailAccount> stored = await _accountStore.GetAllAsync();
            Accounts.Clear();
            foreach (MailAccount acc in stored.Where(a => a.IsEnabled))
            {
                Accounts.Add(acc);
            }

            HasNoAccounts = Accounts.Count == 0;
            if (HasNoAccounts)
            {
                SelectedAccount = null;
                ClearRamState(showBanner: false);
                return;
            }

            SelectedAccount = (previousAccountId is not null
                    ? Accounts.FirstOrDefault(a => string.Equals(a.Id, previousAccountId, StringComparison.OrdinalIgnoreCase))
                    : null)
                ?? Accounts.FirstOrDefault(a => a.IsDefault)
                ?? Accounts[0];
            await LoadFoldersAndMessagesAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Warning, AppLocalization.Get("Mailbox_FoldersErrTitle"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task LoadFoldersAndMessagesAsync()
    {
        ClearDetailPane();
        _lastFolderInfos = [];
        _lastSummaries = [];
        Folders.Clear();
        Messages.Clear();
        SelectedFolder = null;

        if (SelectedAccount is null)
        {
            return;
        }

        string accountId = SelectedAccount.Id;
        (long version, CancellationToken ct) = _loadCoordinator.BeginScope();
        await RunMailboxActionAsync("Mailbox_FoldersErrTitle", InfoBarSeverity.Warning, version, async () =>
        {
            IReadOnlyList<FolderInfo> folderInfos = await _readService.ListFoldersAsync(accountId, ct);
            if (!IsCurrentLoad(version, accountId))
            {
                return;
            }

            FolderInfo[] usable = folderInfos.Where(f => f.CanHoldMessages).ToArray();
            _lastFolderInfos = usable;
            foreach (FolderInfo info in usable)
            {
                Folders.Add(MailboxFolderOption.FromFolderInfo(info));
            }

            SelectedFolder = Folders.FirstOrDefault(f => f.Role == FolderRole.Inbox) ?? Folders.FirstOrDefault();
            CurrentPage = 1;
            await LoadMessagesCoreAsync(version, accountId, ct);
        });
    }

    public async Task LoadMessagesAsync()
    {
        if (SelectedAccount is null || SelectedFolder is null)
        {
            return;
        }

        string accountId = SelectedAccount.Id;
        (long version, CancellationToken ct) = _loadCoordinator.BeginScope();
        await RunMailboxActionAsync("Mailbox_MessagesErrTitle", InfoBarSeverity.Warning, version, () =>
            LoadMessagesCoreAsync(version, accountId, ct));
    }

    public async Task OpenMessageAsync(MailboxMessageItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (SelectedAccount is null)
        {
            return;
        }

        string accountId = SelectedAccount.Id;
        (long version, CancellationToken ct) = _loadCoordinator.BeginScope();
        await RunMailboxActionAsync("Mailbox_OpenErrTitle", InfoBarSeverity.Warning, version, async () =>
        {
            EmailDetailDto detail = await _readService.GetEmailAsync(item.Folder, item.Uid, accountId, cancellationToken: ct);
            if (!IsCurrentLoad(version, accountId))
            {
                return;
            }

            bool openAsDraft = detail.IsDraft || SelectedFolder?.Role == FolderRole.Drafts;
            if (openAsDraft)
            {
                DetailPane.Clear();
                DraftEditor.LoadDraft(detail);
            }
            else
            {
                DraftEditor.Clear();
                DetailPane.Load(detail);
            }

            NotifyPaneVisibilities();
        });
    }

    public void StartNewDraft()
    {
        DetailPane.Clear();
        DraftEditor.StartNew();
        NotifyPaneVisibilities();
    }

    public Task SaveDraftAsync() => ExecuteDraftActionAsync(
        () => DraftEditor.SaveAsync(SelectedAccount!.Id, isDraftsFolderSelected: SelectedFolder?.Role == FolderRole.Drafts),
        clearDetailOnSuccess: false);

    public Task SendDraftNowAsync() => ExecuteDraftActionAsync(
        () => DraftEditor.SendNowAsync(SelectedAccount!.Id),
        clearDetailOnSuccess: true);

    public Task DeleteCurrentDraftAsync() => ExecuteDraftActionAsync(
        () => DraftEditor.DeleteAsync(SelectedAccount!.Id),
        clearDetailOnSuccess: true);

    public async Task ToggleSelectedReadAsync()
    {
        EmailDetailDto? selected = DetailPane.SelectedEmail;
        if (SelectedAccount is null || selected is null)
        {
            return;
        }

        string accountId = SelectedAccount.Id;
        (long version, CancellationToken ct) = _loadCoordinator.BeginScope();
        await RunMailboxActionAsync("Mailbox_StateErrTitle", InfoBarSeverity.Warning, version, async () =>
        {
            bool nextRead = !selected.IsRead;
            OperationSummaryResult result = await _organizeService.MarkEmailsAsync(
                selected.Folder,
                new[] { selected.Uid },
                isRead: nextRead,
                accountSelector: accountId,
                cancellationToken: ct);

            DetailPane.UpdateReadState(nextRead);
            ShowStatus(InfoBarSeverity.Success, AppLocalization.Get("Mailbox_StateUpdatedTitle"), result.Message);
            await LoadMessagesCoreAsync(version, accountId, ct);
        });
    }

    public async Task TrashSelectedEmailAsync()
    {
        EmailDetailDto? selected = DetailPane.SelectedEmail;
        if (SelectedAccount is null || selected is null)
        {
            return;
        }

        string accountId = SelectedAccount.Id;
        (long version, CancellationToken ct) = _loadCoordinator.BeginScope();
        await RunMailboxActionAsync("Mailbox_TrashErrTitle", InfoBarSeverity.Warning, version, async () =>
        {
            OperationSummaryResult result = await _organizeService.TrashEmailsAsync(
                selected.Folder,
                new[] { selected.Uid },
                accountId,
                ct);

            ClearDetailPane();
            ShowStatus(InfoBarSeverity.Informational, AppLocalization.Get("Mailbox_TrashedTitle"), result.Message);
            await LoadMessagesCoreAsync(version, accountId, ct);
        });
    }

    public async Task DownloadAttachmentAsync(AttachmentInfoDto attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        EmailDetailDto? selected = DetailPane.SelectedEmail;
        if (SelectedAccount is null || selected is null)
        {
            return;
        }

        string accountId = SelectedAccount.Id;
        (long version, CancellationToken ct) = _loadCoordinator.BeginScope();
        await RunMailboxActionAsync("Mailbox_AttachErrTitle", InfoBarSeverity.Error, version, async () =>
        {
            DownloadedAttachmentDto downloaded = await _readService.DownloadAttachmentAsync(
                selected.Folder,
                selected.Uid,
                attachment.PartId,
                accountSelector: accountId,
                cancellationToken: ct);

            ShowStatus(
                InfoBarSeverity.Success,
                AppLocalization.Get("Mailbox_AttachOkTitle"),
                AppLocalization.Format("Mailbox_AttachOkMsg", downloaded.FileName, downloaded.SavedPath));
        });
    }

    public async Task GoToPreviousPageAsync()
    {
        if (!CanGoToPreviousPage)
        {
            return;
        }

        CurrentPage--;
        await LoadMessagesAsync();
    }

    public async Task GoToNextPageAsync()
    {
        if (!CanGoToNextPage)
        {
            return;
        }

        CurrentPage++;
        await LoadMessagesAsync();
    }

    public void ClearRamState(bool showBanner = true)
    {
        _loadCoordinator.InvalidateAndCancel();
        _lastFolderInfos = [];
        _lastSummaries = [];
        Folders.Clear();
        Messages.Clear();
        SelectedFolder = null;
        ClearDetailPane();
        CurrentPage = 1;
        TotalMatches = 0;
        HasPreviousPage = false;
        HasNextPage = false;
        PageSummaryText = AppLocalization.Get("Mailbox_RamClearedSummary");
        if (showBanner)
        {
            ShowStatus(
                InfoBarSeverity.Informational,
                AppLocalization.Get("Mailbox_RamClearedTitle"),
                AppLocalization.Get("Mailbox_RamClearedMsg"));
        }
    }

    public void ShowStatus(InfoBarSeverity severity, string title, string message)
    {
        StatusSeverity = severity;
        StatusTitle = title;
        StatusMessage = message;
        IsStatusOpen = true;
    }

    private async Task LoadMessagesCoreAsync(long version, string accountId, CancellationToken ct)
    {
        if (SelectedFolder is null || !IsCurrentLoad(version, accountId))
        {
            return;
        }

        EmailSearchQuery query = new(
            Folder: SelectedFolder.FullName,
            Text: string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim(),
            Page: CurrentPage,
            PageSize: DefaultPageSize);

        EmailSearchResult result = await _readService.SearchEmailsAsync(query, accountId, ct);
        if (!IsCurrentLoad(version, accountId))
        {
            return;
        }

        _lastSummaries = result.Items;
        Messages.Clear();
        foreach (EmailSummaryDto item in result.Items)
        {
            Messages.Add(MailboxMessageItem.FromSummary(item));
        }

        TotalMatches = result.TotalMatches;
        int totalPages = Math.Max(1, (int)Math.Ceiling(TotalMatches / (double)DefaultPageSize));
        HasPreviousPage = CurrentPage > 1;
        HasNextPage = CurrentPage < totalPages;
        RefreshPageSummaryLabel();
    }

    private async Task RunMailboxActionAsync(string errorTitleKey, InfoBarSeverity errorSeverity, long version, Func<Task> action)
    {
        IsBusy = true;
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            // Carga cancelada por cambio rápido de cuenta/carpeta o vaciado de RAM
        }
        catch (Exception ex) when (ex is InvalidOperationException or MailPermissionException)
        {
            if (_loadCoordinator.IsCurrent(version))
            {
                ShowStatus(errorSeverity, AppLocalization.Get(errorTitleKey), ex.Message);
            }
        }
        catch (Exception ex)
        {
            if (_loadCoordinator.IsCurrent(version))
            {
                ShowStatus(errorSeverity, AppLocalization.Get(errorTitleKey), HumanErrorMapper.Map(ex));
            }
        }
        finally
        {
            if (_loadCoordinator.IsCurrent(version))
            {
                IsBusy = false;
            }
        }
    }

    private async Task ExecuteDraftActionAsync(Func<Task<DraftActionOutcome>> operation, bool clearDetailOnSuccess)
    {
        if (SelectedAccount is null)
        {
            return;
        }

        string accountId = SelectedAccount.Id;
        (long version, CancellationToken ct) = _loadCoordinator.BeginScope();
        IsBusy = true;
        try
        {
            DraftActionOutcome outcome = await operation();
            ShowStatus(outcome.Severity, outcome.Title, outcome.Message);
            if (outcome.Succeeded && clearDetailOnSuccess)
            {
                ClearDetailPane();
            }

            if (outcome.ShouldRefreshList && IsCurrentLoad(version, accountId))
            {
                await LoadMessagesCoreAsync(version, accountId, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Acción cancelada
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("Mailbox_DraftSaveErrTitle"), HumanErrorMapper.Map(ex));
        }
        finally
        {
            if (_loadCoordinator.IsCurrent(version))
            {
                IsBusy = false;
            }
        }
    }

    private bool IsCurrentLoad(long version, string accountId) =>
        _loadCoordinator.IsCurrent(version) &&
        SelectedAccount is not null &&
        string.Equals(SelectedAccount.Id, accountId, StringComparison.OrdinalIgnoreCase);

    private void ClearDetailPane()
    {
        DetailPane.Clear();
        DraftEditor.Clear();
        NotifyPaneVisibilities();
    }

    private void NotifyPaneVisibilities()
    {
        OnPropertyChanged(nameof(EmptyDetailVisibility));
        OnPropertyChanged(nameof(ReadPaneVisibility));
        OnPropertyChanged(nameof(DraftEditorVisibility));
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (_lastFolderInfos.Length > 0)
        {
            string? selectedFolderName = SelectedFolder?.FullName;
            Folders.Clear();
            foreach (FolderInfo info in _lastFolderInfos)
            {
                Folders.Add(MailboxFolderOption.FromFolderInfo(info));
            }

            if (selectedFolderName is not null)
            {
                SelectedFolder = Folders.FirstOrDefault(f => string.Equals(f.FullName, selectedFolderName, StringComparison.OrdinalIgnoreCase));
            }
        }

        if (_lastSummaries.Count > 0)
        {
            Messages.Clear();
            foreach (EmailSummaryDto summary in _lastSummaries)
            {
                Messages.Add(MailboxMessageItem.FromSummary(summary));
            }
        }

        RefreshPageSummaryLabel();
    }

    private void RefreshPageSummaryLabel()
    {
        if (Messages.Count == 0 && TotalMatches == 0)
        {
            PageSummaryText = AppLocalization.Get("Mailbox_InitialSummary");
            return;
        }

        int totalPages = Math.Max(1, (int)Math.Ceiling(TotalMatches / (double)DefaultPageSize));
        PageSummaryText = AppLocalization.Format("Mailbox_PageSummary", TotalMatches, CurrentPage, totalPages);
    }
}
