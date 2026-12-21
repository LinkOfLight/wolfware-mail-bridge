using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.App.ViewModels;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.App.Views;

public sealed partial class AccountsPage : Page
{
    public AccountsPage()
    {
        ViewModel = App.Current.Services.GetRequiredService<AccountsViewModel>();
        Text = App.Current.Text;
        InitializeComponent();
    }

    public AccountsViewModel ViewModel { get; }

    public UiText Text { get; }

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        await RunSafeAsync(ViewModel.LoadAccountsAsync);
    }

    private void OnPageUnloaded(object sender, RoutedEventArgs e)
    {
        Bindings.StopTracking();
    }

    private async void OnAddAccountClick(object sender, RoutedEventArgs e)
    {
        await RunSafeAsync(async () =>
        {
            AccountWizardViewModel wizardVm = App.Current.Services.GetRequiredService<AccountWizardViewModel>();
            AccountWizardDialog dialog = new(wizardVm);
            ContentDialogResult? result = await App.Current.Dialogs.TryShowAsync(dialog, XamlRoot);
            if (result == ContentDialogResult.Primary)
            {
                await ViewModel.LoadAccountsAsync();
                ViewModel.ShowStatus(
                    InfoBarSeverity.Success,
                    AppLocalization.Get("Accounts_StatusSavedTitle"),
                    AppLocalization.Get("Accounts_StatusSavedMsg"));
            }
        });
    }

    private async void OnEditAccountClick(object sender, RoutedEventArgs e)
    {
        if (GetAccountFromSender(sender) is not AccountCardItem item)
        {
            return;
        }

        await RunSafeAsync(async () =>
        {
            AccountWizardViewModel wizardVm = App.Current.Services.GetRequiredService<AccountWizardViewModel>();
            wizardVm.LoadForEdit(item.Account);
            AccountWizardDialog dialog = new(wizardVm);
            ContentDialogResult? result = await App.Current.Dialogs.TryShowAsync(dialog, XamlRoot);
            if (result == ContentDialogResult.Primary)
            {
                await ViewModel.LoadAccountsAsync();
                ViewModel.ShowStatus(
                    InfoBarSeverity.Success,
                    AppLocalization.Get("Accounts_StatusUpdatedTitle"),
                    AppLocalization.Format("Accounts_StatusUpdatedMsg", item.HeaderTitle));
            }
        });
    }

    private async void OnRefreshAllClick(object sender, RoutedEventArgs e) =>
        await RunSafeAsync(ViewModel.RefreshAllStatsAsync);

    private async void OnRefreshAccountClick(object sender, RoutedEventArgs e)
    {
        if (GetAccountFromSender(sender) is AccountCardItem item)
        {
            await RunSafeAsync(() => ViewModel.RefreshStatsAsync(item));
        }
    }

    private async void OnOpenWebmailClick(object sender, RoutedEventArgs e)
    {
        if (GetAccountFromSender(sender) is AccountCardItem item)
        {
            await RunSafeAsync(() => ViewModel.OpenWebmailAsync(item));
        }
    }

    private async void OnTestAccountClick(object sender, RoutedEventArgs e)
    {
        if (GetAccountFromSender(sender) is AccountCardItem item)
        {
            await RunSafeAsync(() => ViewModel.TestAccountConnectionAsync(item));
        }
    }

    private async void OnSetDefaultClick(object sender, RoutedEventArgs e)
    {
        if (GetAccountFromSender(sender) is AccountCardItem item)
        {
            await RunSafeAsync(() => ViewModel.SetDefaultAsync(item));
        }
    }

    private async void OnToggleEnabledClick(object sender, RoutedEventArgs e)
    {
        if (GetAccountFromSender(sender) is AccountCardItem item)
        {
            await RunSafeAsync(() => ViewModel.ToggleEnabledAsync(item));
        }
    }

    private async void OnDeleteAccountClick(object sender, RoutedEventArgs e)
    {
        if (GetAccountFromSender(sender) is not AccountCardItem item)
        {
            return;
        }

        await RunSafeAsync(async () =>
        {
            ContentDialog confirm = new()
            {
                Title = AppLocalization.Get("Accounts_DeleteTitle"),
                Content = AppLocalization.Format("Accounts_DeleteBody", item.HeaderTitle),
                PrimaryButtonText = AppLocalization.Get("Accounts_DeleteConfirm"),
                CloseButtonText = AppLocalization.Get("Accounts_Cancel"),
                DefaultButton = ContentDialogButton.Close,
            };

            if (await App.Current.Dialogs.TryShowAsync(confirm, XamlRoot) == ContentDialogResult.Primary)
            {
                await ViewModel.DeleteAccountAsync(item);
            }
        });
    }

    private async Task RunSafeAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ViewModel.ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("Accounts_StatusCheckError"), HumanErrorMapper.Map(ex));
        }
    }

    private static AccountCardItem? GetAccountFromSender(object sender) =>
        (sender as FrameworkElement)?.Tag as AccountCardItem;
}
