using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.App.ViewModels;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.App.Views;

public sealed partial class PermissionsActivityPage : Page
{
    private int _suppressionDepth = 1;

    public PermissionsActivityPage()
    {
        ViewModel = App.Current.Services.GetRequiredService<PermissionsActivityViewModel>();
        Text = App.Current.Text;
        InitializeComponent();
    }

    public PermissionsActivityViewModel ViewModel { get; }

    public UiText Text { get; }

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.LoadAsync();
            OutboxToggle.IsOn = ViewModel.RestrictOutgoingAttachmentsToFolder;
            StartupToggle.IsOn = ViewModel.StartupTaskIsEnabled;
            TrayToggle.IsOn = ViewModel.MinimizeToTrayOnClose;
            LanguageCombo.SelectedIndex = ViewModel.SelectedLanguageIndex;
            BackdropCombo.SelectedIndex = ViewModel.SelectedBackdropIndex;
            ThemeCombo.SelectedIndex = ViewModel.SelectedThemeIndex;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
        finally
        {
            _suppressionDepth = Math.Max(0, _suppressionDepth - 1);
        }
    }

    private void OnPageUnloaded(object sender, RoutedEventArgs e)
    {
        Bindings.StopTracking();
    }

    private async void OnLanguageSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressionDepth > 0 || LanguageCombo.SelectedIndex < 0)
        {
            return;
        }

        _suppressionDepth++;
        try
        {
            int selectedIndex = LanguageCombo.SelectedIndex;
            await ViewModel.SaveLanguagePreferenceAsync(selectedIndex);
            LanguageCombo.SelectedIndex = -1;
            LanguageCombo.SelectedIndex = selectedIndex;
            int backdropIndex = BackdropCombo.SelectedIndex;
            BackdropCombo.SelectedIndex = -1;
            BackdropCombo.SelectedIndex = backdropIndex;
            int themeIndex = ThemeCombo.SelectedIndex;
            ThemeCombo.SelectedIndex = -1;
            ThemeCombo.SelectedIndex = themeIndex;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
        finally
        {
            _suppressionDepth--;
        }
    }

    private void OnAppearanceSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressionDepth > 0 || BackdropCombo.SelectedIndex < 0 || ThemeCombo.SelectedIndex < 0)
        {
            return;
        }

        ViewModel.SaveAppearancePreference(BackdropCombo.SelectedIndex, ThemeCombo.SelectedIndex);
    }

    private async void OnStartupToggleChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressionDepth > 0)
        {
            return;
        }

        _suppressionDepth++;
        try
        {
            await ViewModel.SetStartupTaskEnabledAsync(StartupToggle.IsOn);
            StartupToggle.IsOn = ViewModel.StartupTaskIsEnabled;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
        finally
        {
            _suppressionDepth--;
        }
    }

    private async void OnOpenStartupSettingsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.OpenWindowsStartupSettingsAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }

    private void OnTrayToggleChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressionDepth > 0)
        {
            return;
        }

        ViewModel.SaveMinimizeToTrayPreference(TrayToggle.IsOn);
    }

    private void OnToggleKillSwitchClick(object sender, RoutedEventArgs e)
    {
        ViewModel.ToggleAiKillSwitch();
    }

    private void OnOutboxToggleChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressionDepth > 0)
        {
            return;
        }

        _suppressionDepth++;
        try
        {
            ViewModel.SaveOutgoingAttachmentsPolicy(OutboxToggle.IsOn, ViewModel.OutgoingAttachmentsDirectory);
            OutboxToggle.IsOn = ViewModel.RestrictOutgoingAttachmentsToFolder;
        }
        finally
        {
            _suppressionDepth--;
        }
    }

    private void OnSaveOutboxFolderClick(object sender, RoutedEventArgs e)
    {
        ViewModel.SaveOutgoingAttachmentsPolicy(OutboxToggle.IsOn, ViewModel.OutgoingAttachmentsDirectory);
    }

    private void OnOpenOutboxFolderClick(object sender, RoutedEventArgs e)
    {
        ViewModel.OpenOutgoingAttachmentsFolder();
    }

    private async void OnActivateAutonomousModeClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not AccountPermissionItem item)
        {
            return;
        }

        try
        {
            ContentDialog confirm = new()
            {
                Title = AppLocalization.Get("PermPage_AutoConfirmTitle"),
                Content = AppLocalization.Format("PermPage_AutoConfirmBody", item.Title),
                PrimaryButtonText = AppLocalization.Get("PermPage_AutoConfirmBtn"),
                CloseButtonText = AppLocalization.Get("Accounts_Cancel"),
                DefaultButton = ContentDialogButton.Close,
            };

            if (await App.Current.Dialogs.TryShowAsync(confirm, XamlRoot) == ContentDialogResult.Primary)
            {
                await ViewModel.ActivateFullAutonomousModeAsync(item);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }

    private async void OnSavePermissionsClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is AccountPermissionItem item)
        {
            try
            {
                await ViewModel.SaveAccountPermissionsAsync(item);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                System.Diagnostics.Debug.WriteLine(ex.Message);
            }
        }
    }

    private async void OnRefreshActivityClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.LoadActivitiesAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }

    private async void OnClearActivityClick(object sender, RoutedEventArgs e)
    {
        try
        {
            ContentDialog confirm = new()
            {
                Title = AppLocalization.Get("PermPage_ClearConfirmTitle"),
                Content = AppLocalization.Get("PermPage_ClearConfirmBody"),
                PrimaryButtonText = AppLocalization.Get("PermPage_ClearConfirmBtn"),
                CloseButtonText = AppLocalization.Get("Accounts_Cancel"),
                DefaultButton = ContentDialogButton.Close,
            };

            if (await App.Current.Dialogs.TryShowAsync(confirm, XamlRoot) == ContentDialogResult.Primary)
            {
                await ViewModel.ClearActivitiesAsync();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }
}
