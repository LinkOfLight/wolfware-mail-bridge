using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.App.ViewModels;

namespace WolfWare.MailBridge.App.Views;

public sealed partial class AiClientsPage : Page
{
    private int _suppressionDepth = 1;

    public AiClientsPage()
    {
        ViewModel = App.Current.Services.GetRequiredService<AiClientsViewModel>();
        Text = App.Current.Text;
        InitializeComponent();
    }

    public AiClientsViewModel ViewModel { get; }

    public UiText Text { get; }

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            ViewModel.RefreshClients();
            ViewModel.RefreshWebMcpState();
            await ViewModel.RefreshWebProfilesAsync();
            WebMcpToggle.IsOn = ViewModel.IsWebMcpEnabled;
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

    private void OnRefreshClientsClick(object sender, RoutedEventArgs e)
    {
        ViewModel.RefreshClients();
    }

    private void OnToggleClientClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is AiClientCardItem item)
        {
            ViewModel.ToggleConnection(item);
        }
    }

    private async void OnWebMcpToggleChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressionDepth > 0)
        {
            return;
        }

        _suppressionDepth++;
        try
        {
            await ViewModel.SetWebMcpEnabledAsync(WebMcpToggle.IsOn, ViewModel.WebMcpPort);
            WebMcpToggle.IsOn = ViewModel.IsWebMcpEnabled;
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

    private void OnSavePublicUrlClick(object sender, RoutedEventArgs e) =>
        ViewModel.SavePublicBaseUrl();

    private async void OnCreateWebProfileClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await ViewModel.CreateWebProfileAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }

    private void OnCopyWebProfileCodeClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is WebAccessProfileItem item)
        {
            ViewModel.CopyWebProfileCode(item);
        }
    }

    private async void OnRotateWebProfileCodeClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is WebAccessProfileItem item)
        {
            try
            {
                await ViewModel.RotateWebProfileCodeAsync(item);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                System.Diagnostics.Debug.WriteLine(ex.Message);
            }
        }
    }

    private async void OnToggleWebProfileClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is WebAccessProfileItem item)
        {
            try
            {
                await ViewModel.ToggleWebProfileEnabledAsync(item);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                System.Diagnostics.Debug.WriteLine(ex.Message);
            }
        }
    }

    private async void OnDeleteWebProfileClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is WebAccessProfileItem item)
        {
            try
            {
                await ViewModel.DeleteWebProfileAsync(item);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                System.Diagnostics.Debug.WriteLine(ex.Message);
            }
        }
    }

    private void OnCopyWebEndpointClick(object sender, RoutedEventArgs e) =>
        ViewModel.CopyTextToClipboard(Text.AiPageWebPortHeader, ViewModel.WebMcpEndpointUrl);

    private void OnCopyWebTokenClick(object sender, RoutedEventArgs e) =>
        ViewModel.CopyBearerToken();

    private void OnRotateWebTokenClick(object sender, RoutedEventArgs e) =>
        ViewModel.RotateBearerToken();

    private void OnCopyOpenAiCmdClick(object sender, RoutedEventArgs e) =>
        ViewModel.CopyTextToClipboard(Text.AiPageWebChatGptHeader, ViewModel.OpenAiTunnelCommand);

    private void OnCopyCloudflareCmdClick(object sender, RoutedEventArgs e) =>
        ViewModel.CopyTextToClipboard(Text.AiPageWebClaudeHeader, ViewModel.CloudflareTunnelCommand);

    private void OnCopyWebHttpJsonClick(object sender, RoutedEventArgs e) =>
        ViewModel.CopyTextToClipboard(Text.AiPageWebHttpJsonHeader, ViewModel.StreamableHttpJsonSnippet);

    private void OnCopyJsonClick(object sender, RoutedEventArgs e) =>
        ViewModel.CopyTextToClipboard(Text.AiPageJsonCardHeader, ViewModel.UniversalJsonSnippet);

    private void OnCopyTomlClick(object sender, RoutedEventArgs e) =>
        ViewModel.CopyTextToClipboard(Text.AiPageTomlCardHeader, ViewModel.TomlSnippet);

    private void OnCopyStdioClick(object sender, RoutedEventArgs e) =>
        ViewModel.CopyTextToClipboard(Text.AiPageStdioCardHeader, ViewModel.StdioCommand);

    private void OnCopyPromptClick(object sender, RoutedEventArgs e) =>
        ViewModel.CopyTextToClipboard(Text.AiPageSupervisedCardHeader, ViewModel.RecommendedPrompt);

    private void OnCopyAutonomousPromptClick(object sender, RoutedEventArgs e) =>
        ViewModel.CopyTextToClipboard(Text.AiPageAutonomousCardHeader, ViewModel.AutonomousPrompt);
}
