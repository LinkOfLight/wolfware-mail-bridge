using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.App.ViewModels;

public sealed partial class AccountPermissionItem : ObservableObject
{
    public AccountPermissionItem(MailAccount account, UiText text)
    {
        ArgumentNullException.ThrowIfNull(account);
        Text = text ?? throw new ArgumentNullException(nameof(text));
        AccountId = account.Id;
        Title = account.FriendlyLabel;
        PermissionIndex = (int)account.EffectivePermissions.Level;
        RequireConfirmation = account.EffectivePermissions.RequireConfirmationBeforeSendOrDelete;
    }

    public UiText Text { get; }

    public string AccountId { get; }

    public string Title { get; }

    [ObservableProperty]
    public partial int PermissionIndex { get; set; }

    [ObservableProperty]
    public partial bool RequireConfirmation { get; set; }
}

public sealed record ActivityDisplayItem(
    string TimeLabel,
    string SourceAndAccount,
    string Summary,
    string StatusLabel);

public sealed partial class PermissionsActivityViewModel : ObservableObject
{
    private readonly AccountStore _accountStore;
    private readonly ActivityLogStore _activityLogStore;
    private readonly AppPreferencesStore _preferencesStore;
    private readonly StartupTaskService _startupTaskService;
    private readonly UiText _text;

    public PermissionsActivityViewModel(
        AccountStore accountStore,
        ActivityLogStore activityLogStore,
        AppPreferencesStore preferencesStore,
        StartupTaskService startupTaskService,
        UiText text)
    {
        _accountStore = accountStore ?? throw new ArgumentNullException(nameof(accountStore));
        _activityLogStore = activityLogStore ?? throw new ArgumentNullException(nameof(activityLogStore));
        _preferencesStore = preferencesStore ?? throw new ArgumentNullException(nameof(preferencesStore));
        _startupTaskService = startupTaskService ?? throw new ArgumentNullException(nameof(startupTaskService));
        _text = text ?? throw new ArgumentNullException(nameof(text));

        AppPreferences prefs = _preferencesStore.Load();
        MinimizeToTrayOnClose = prefs.MinimizeToTrayOnClose;
        SelectedLanguageIndex = (int)prefs.Language;
        SelectedBackdropIndex = (int)prefs.Backdrop;
        SelectedThemeIndex = (int)prefs.Theme;
    }

    public ObservableCollection<AccountPermissionItem> AccountPermissions { get; } = [];

    public ObservableCollection<ActivityDisplayItem> Activities { get; } = [];

    [ObservableProperty]
    public partial int SelectedLanguageIndex { get; set; }

    [ObservableProperty]
    public partial int SelectedBackdropIndex { get; set; }

    [ObservableProperty]
    public partial int SelectedThemeIndex { get; set; }

    [ObservableProperty]
    public partial bool MinimizeToTrayOnClose { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanToggleStartupDirectly))]
    public partial bool StartupTaskIsSupported { get; set; }

    [ObservableProperty]
    public partial bool StartupTaskIsEnabled { get; set; }

    [ObservableProperty]
    public partial string StartupTaskDescription { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartupSettingsButtonVisibility))]
    [NotifyPropertyChangedFor(nameof(CanToggleStartupDirectly))]
    public partial bool StartupRequiresWindowsSettings { get; set; }

    public bool CanToggleStartupDirectly => StartupTaskIsSupported && !StartupRequiresWindowsSettings;

    public Visibility StartupSettingsButtonVisibility =>
        StartupRequiresWindowsSettings ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    public partial bool HasNoAccounts { get; set; } = true;

    [ObservableProperty]
    public partial bool HasNoActivities { get; set; } = true;

    [ObservableProperty]
    public partial bool IsStatusOpen { get; set; }

    [ObservableProperty]
    public partial string StatusTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial InfoBarSeverity StatusSeverity { get; set; } = InfoBarSeverity.Informational;

    public async Task LoadAsync()
    {
        try
        {
            AppPreferences prefs = _preferencesStore.Load();
            MinimizeToTrayOnClose = prefs.MinimizeToTrayOnClose;
            SelectedLanguageIndex = (int)prefs.Language;
            SelectedBackdropIndex = (int)prefs.Backdrop;
            SelectedThemeIndex = (int)prefs.Theme;

            StartupTaskStatusInfo startupStatus = await _startupTaskService.GetStatusAsync();
            ApplyStartupStatus(startupStatus);

            IReadOnlyList<MailAccount> accounts = await _accountStore.GetAllAsync();
            AccountPermissions.Clear();
            foreach (MailAccount account in accounts)
            {
                AccountPermissions.Add(new AccountPermissionItem(account, _text));
            }

            HasNoAccounts = AccountPermissions.Count == 0;
            await LoadActivitiesAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("PermPage_Title"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task LoadActivitiesAsync()
    {
        try
        {
            IReadOnlyList<ActivityLogEntry> entries = await _activityLogStore.GetRecentAsync(limit: 100);
            Activities.Clear();
            string doneLabel = AppLocalization.Get("PermPage_ActivityDone");
            string blockedLabel = AppLocalization.Get("PermPage_ActivityBlocked");
            foreach (ActivityLogEntry entry in entries)
            {
                string time = entry.TimestampUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", AppLocalization.CurrentCulture);
                string accountText = string.IsNullOrWhiteSpace(entry.AccountLabel)
                    ? entry.Source
                    : $"{entry.Source} · {entry.AccountLabel}";
                string statusText = entry.Succeeded ? doneLabel : blockedLabel;
                Activities.Add(new ActivityDisplayItem(time, accountText, entry.Summary, statusText));
            }

            HasNoActivities = Activities.Count == 0;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Warning, AppLocalization.Get("PermPage_ActivitySection"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task SaveLanguagePreferenceAsync(int languageIndex)
    {
        try
        {
            AppLanguagePreference pref = languageIndex switch
            {
                1 => AppLanguagePreference.Spanish,
                2 => AppLanguagePreference.English,
                _ => AppLanguagePreference.Auto,
            };

            SelectedLanguageIndex = (int)pref;
            AppPreferences current = _preferencesStore.Load();
            _preferencesStore.Save(current with { Language = pref });
            AppLocalization.Configure(pref, App.GetWindowsPrimaryLanguageTag());

            StartupTaskStatusInfo startupStatus = await _startupTaskService.GetStatusAsync();
            ApplyStartupStatus(startupStatus);
            await LoadActivitiesAsync();

            ShowStatus(
                InfoBarSeverity.Informational,
                AppLocalization.Get("PermPage_PrefSavedTitle"),
                AppLocalization.Get("PermPage_LangUpdatedMsg"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("PermPage_LanguageHeader"), HumanErrorMapper.Map(ex));
        }
    }

    public void SaveAppearancePreference(int backdropIndex, int themeIndex)
    {
        try
        {
            AppBackdropPreference backdrop = backdropIndex switch
            {
                1 => AppBackdropPreference.Mica,
                2 => AppBackdropPreference.Acrylic,
                _ => AppBackdropPreference.MicaAlt,
            };

            AppThemePreference theme = themeIndex switch
            {
                1 => AppThemePreference.Light,
                2 => AppThemePreference.Dark,
                _ => AppThemePreference.System,
            };

            SelectedBackdropIndex = (int)backdrop;
            SelectedThemeIndex = (int)theme;

            AppPreferences current = _preferencesStore.Load();
            _preferencesStore.Save(current with { Backdrop = backdrop, Theme = theme });
            App.Current.ApplyAppearance(backdrop, theme);

            ShowStatus(
                InfoBarSeverity.Informational,
                AppLocalization.Get("PermPage_PrefSavedTitle"),
                AppLocalization.Get("PermPage_AppearanceUpdatedMsg"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("PermPage_BackdropHeader"), HumanErrorMapper.Map(ex));
        }
    }

    public void SaveMinimizeToTrayPreference(bool enabled)
    {
        try
        {
            MinimizeToTrayOnClose = enabled;
            AppPreferences current = _preferencesStore.Load();
            _preferencesStore.Save(current with { MinimizeToTrayOnClose = enabled });
            ShowStatus(
                InfoBarSeverity.Informational,
                AppLocalization.Get("PermPage_PrefSavedTitle"),
                AppLocalization.Get(enabled ? "PermPage_TrayOnMsg" : "PermPage_TrayOffMsg"));
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("PermPage_TrayHeader"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task SaveAccountPermissionsAsync(AccountPermissionItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        try
        {
            AccountPermissionLevel level = item.PermissionIndex switch
            {
                0 => AccountPermissionLevel.ReadOnly,
                1 => AccountPermissionLevel.ReadAndDrafts,
                _ => AccountPermissionLevel.FullAccess,
            };

            await _accountStore.UpdatePermissionsAsync(
                item.AccountId,
                new AccountPermissions(level, item.RequireConfirmation));

            ShowStatus(
                InfoBarSeverity.Success,
                AppLocalization.Get("PermPage_SavedTitle"),
                AppLocalization.Format("PermPage_SavedMsg", item.Title));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("PermPage_SavedTitle"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task ActivateFullAutonomousModeAsync(AccountPermissionItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        try
        {
            item.PermissionIndex = (int)AccountPermissionLevel.FullAccess;
            item.RequireConfirmation = false;

            await _accountStore.UpdatePermissionsAsync(item.AccountId, Core.Accounts.AccountPermissions.FullAutonomousPreset);
            ShowStatus(
                InfoBarSeverity.Success,
                AppLocalization.Get("PermPage_AutoEnabledTitle"),
                AppLocalization.Format("PermPage_AutoEnabledMsg", item.Title));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("PermPage_AutoEnabledTitle"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task SetStartupTaskEnabledAsync(bool enabled)
    {
        try
        {
            StartupTaskStatusInfo status = await _startupTaskService.SetEnabledAsync(enabled);
            ApplyStartupStatus(status);
            ShowStatus(
                status.RequiresWindowsSettings ? InfoBarSeverity.Warning : InfoBarSeverity.Informational,
                AppLocalization.Get("PermPage_StartupTitle"),
                status.StatusDescription);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("PermPage_StartupTitle"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task OpenWindowsStartupSettingsAsync()
    {
        try
        {
            bool opened = await StartupTaskService.OpenWindowsStartupSettingsAsync();
            if (!opened)
            {
                ShowStatus(
                    InfoBarSeverity.Warning,
                    AppLocalization.Get("PermPage_StartupOpenErrTitle"),
                    AppLocalization.Get("PermPage_StartupOpenErrMsg"));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Warning, AppLocalization.Get("PermPage_StartupOpenErrTitle"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task ClearActivitiesAsync()
    {
        try
        {
            await _activityLogStore.ClearAsync();
            await LoadActivitiesAsync();
            ShowStatus(
                InfoBarSeverity.Informational,
                AppLocalization.Get("PermPage_HistoryClearedTitle"),
                AppLocalization.Get("PermPage_HistoryClearedMsg"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("PermPage_ActivitySection"), HumanErrorMapper.Map(ex));
        }
    }

    private void ApplyStartupStatus(StartupTaskStatusInfo status)
    {
        StartupTaskIsSupported = status.IsSupported;
        StartupTaskIsEnabled = status.IsEnabled;
        StartupRequiresWindowsSettings = status.RequiresWindowsSettings;
        StartupTaskDescription = status.StatusDescription;
    }

    private void ShowStatus(InfoBarSeverity severity, string title, string message)
    {
        StatusSeverity = severity;
        StatusTitle = title;
        StatusMessage = message;
        IsStatusOpen = true;
    }
}
