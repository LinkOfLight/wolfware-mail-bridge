using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Autodiscover;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Mail;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.App.ViewModels;

public sealed partial class AccountsViewModel : ObservableObject, IDisposable
{
    private readonly AccountStore _accountStore;
    private readonly IMailReadService _readService;
    private readonly IMailConnectionProbe _probe;
    private readonly UiText _text;
    private bool _disposed;

    public AccountsViewModel(
        AccountStore accountStore,
        IMailReadService readService,
        IMailConnectionProbe probe,
        UiText text)
    {
        _accountStore = accountStore ?? throw new ArgumentNullException(nameof(accountStore));
        _readService = readService ?? throw new ArgumentNullException(nameof(readService));
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _text = text ?? throw new ArgumentNullException(nameof(text));

        AppLocalization.LanguageChanged += OnLanguageChanged;
    }

    public ObservableCollection<AccountCardItem> Accounts { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    public partial bool IsBusy { get; set; }

    public bool IsNotBusy => !IsBusy;

    [ObservableProperty]
    public partial bool IsEmptyState { get; set; } = true;

    [ObservableProperty]
    public partial bool IsStatusOpen { get; set; }

    [ObservableProperty]
    public partial string StatusTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial InfoBarSeverity StatusSeverity { get; set; } = InfoBarSeverity.Informational;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        AppLocalization.LanguageChanged -= OnLanguageChanged;
    }

    public async Task LoadAccountsAsync()
    {
        try
        {
            IReadOnlyList<MailAccount> stored = await _accountStore.GetAllAsync();
            Accounts.Clear();
            foreach (MailAccount account in stored)
            {
                Accounts.Add(new AccountCardItem(account, _text));
            }

            IsEmptyState = Accounts.Count == 0;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("Accounts_StatusCheckError"), HumanErrorMapper.Map(ex));
        }
    }

    public Task RefreshStatsAsync(AccountCardItem item) => RefreshStatsCoreAsync(item);

    public async Task RefreshAllStatsAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (Accounts.Count == 0)
        {
            await LoadAccountsAsync();
        }

        AccountCardItem[] enabled = Accounts.Where(a => a.Account.IsEnabled).ToArray();
        if (enabled.Length == 0)
        {
            return;
        }

        IsBusy = true;
        try
        {
            using SemaphoreSlim gate = new(3, 3);
            Task[] tasks = enabled.Select(async item =>
            {
                await gate.WaitAsync();
                try
                {
                    await RefreshStatsCoreAsync(item);
                }
                finally
                {
                    gate.Release();
                }
            }).ToArray();

            await Task.WhenAll(tasks);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Warning, AppLocalization.Get("Accounts_StatusCheckError"), HumanErrorMapper.Map(ex));
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task TestAccountConnectionAsync(AccountCardItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.IsBusy = true;
        try
        {
            string? password = await _accountStore.GetPasswordAsync(item.Account.Id);
            if (string.IsNullOrEmpty(password))
            {
                ShowStatus(
                    InfoBarSeverity.Error,
                    AppLocalization.Get("Accounts_StatusPasswordMissingTitle"),
                    AppLocalization.Get("Accounts_StatusPasswordMissingMsg"));
                return;
            }

            ConnectionTestResult result = await _probe.TestCredentialsAsync(
                item.Account.Imap,
                item.Account.Smtp,
                item.Account.Username,
                password);

            ShowStatus(
                result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
                AppLocalization.Get(result.Succeeded ? "Accounts_StatusTestOkTitle" : "Accounts_StatusTestErrTitle"),
                result.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("Accounts_StatusTestErrTitle"), HumanErrorMapper.Map(ex));
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    public async Task SetDefaultAsync(AccountCardItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        try
        {
            await _accountStore.SetDefaultAsync(item.Account.Id);
            await LoadAccountsAsync();
            ShowStatus(
                InfoBarSeverity.Success,
                AppLocalization.Get("Accounts_StatusDefaultTitle"),
                AppLocalization.Format("Accounts_StatusDefaultMsg", item.HeaderTitle));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("Accounts_StatusCheckError"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task ToggleEnabledAsync(AccountCardItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        try
        {
            bool nextState = !item.Account.IsEnabled;
            await _accountStore.SetEnabledAsync(item.Account.Id, nextState);
            await LoadAccountsAsync();
            ShowStatus(
                InfoBarSeverity.Informational,
                AppLocalization.Get(nextState ? "Accounts_StatusEnabledTitle" : "Accounts_StatusPausedTitle"),
                AppLocalization.Format(nextState ? "Accounts_StatusEnabledMsg" : "Accounts_StatusPausedMsg", item.HeaderTitle));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("Accounts_StatusCheckError"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task DeleteAccountAsync(AccountCardItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        try
        {
            await _accountStore.DeleteAsync(item.Account.Id);
            await LoadAccountsAsync();
            ShowStatus(
                InfoBarSeverity.Informational,
                AppLocalization.Get("Accounts_StatusDeletedTitle"),
                AppLocalization.Format("Accounts_StatusDeletedMsg", item.HeaderTitle));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("Accounts_StatusCheckError"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task OpenWebmailAsync(AccountCardItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        try
        {
            WebmailUrlValidationResult validation = WebmailUrlValidator.Validate(item.Account.WebmailUrl, allowPrivateHosts: true);
            if (!validation.IsValid || validation.NormalizedUri is null)
            {
                ShowStatus(
                    InfoBarSeverity.Warning,
                    AppLocalization.Get("Accounts_StatusWebmailInvalidTitle"),
                    validation.ErrorMessage ?? AppLocalization.Get("Accounts_StatusWebmailInvalidMsg"));
                return;
            }

            bool launched = await Launcher.LaunchUriAsync(validation.NormalizedUri);
            if (!launched)
            {
                ShowStatus(
                    InfoBarSeverity.Warning,
                    AppLocalization.Get("Accounts_StatusBrowserErrTitle"),
                    AppLocalization.Get("Accounts_StatusBrowserErrMsg"));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Warning, AppLocalization.Get("Accounts_StatusBrowserErrTitle"), HumanErrorMapper.Map(ex));
        }
    }

    public void ShowStatus(InfoBarSeverity severity, string title, string message)
    {
        StatusSeverity = severity;
        StatusTitle = title;
        StatusMessage = message;
        IsStatusOpen = true;
    }

    private async Task RefreshStatsCoreAsync(AccountCardItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.IsBusy)
        {
            return;
        }

        item.IsBusy = true;
        try
        {
            MailboxStats stats = await _readService.GetMailboxStatsAsync(item.Account.Id);
            item.ApplyLiveStats(stats);
            ShowStatus(
                InfoBarSeverity.Success,
                AppLocalization.Get("Accounts_StatusRefreshedTitle"),
                AppLocalization.Format("Accounts_StatusRefreshedMsg", item.HeaderTitle, stats.TotalMessages, stats.UnreadCount));
        }
        catch (Exception ex) when (ex is InvalidOperationException or MailPermissionException)
        {
            ShowStatus(InfoBarSeverity.Warning, AppLocalization.Get("Accounts_StatusCheckError"), ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Warning, AppLocalization.Get("Accounts_StatusCheckError"), HumanErrorMapper.Map(ex));
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        foreach (AccountCardItem item in Accounts)
        {
            item.RefreshLocalized();
        }
    }
}
