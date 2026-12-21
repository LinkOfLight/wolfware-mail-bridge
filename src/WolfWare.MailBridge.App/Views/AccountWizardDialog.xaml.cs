using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.App.ViewModels;

namespace WolfWare.MailBridge.App.Views;

public sealed partial class AccountWizardDialog : ContentDialog
{
    public AccountWizardDialog(AccountWizardViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        Text = App.Current.Text;
        InitializeComponent();
    }

    public AccountWizardViewModel ViewModel { get; }

    public UiText Text { get; }

    private void OnDialogClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        ViewModel.Dispose();
        Bindings.StopTracking();
    }

    private async void OnDiscoverClick(object sender, RoutedEventArgs e)
    {
        try
        {
            _ = await ViewModel.RunAutodiscoverAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }

    private async void OnTestManualClick(object sender, RoutedEventArgs e)
    {
        try
        {
            _ = await ViewModel.TestManualConnectionAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }

    private async void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        try
        {
            bool saved = await ViewModel.SaveAccountAsync();
            if (!saved)
            {
                args.Cancel = true;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
            args.Cancel = true;
        }
        finally
        {
            deferral.Complete();
        }
    }
}
