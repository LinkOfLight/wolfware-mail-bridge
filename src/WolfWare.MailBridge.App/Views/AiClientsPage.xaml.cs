using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.App.ViewModels;

namespace WolfWare.MailBridge.App.Views;

public sealed partial class AiClientsPage : Page
{
    public AiClientsPage()
    {
        ViewModel = App.Current.Services.GetRequiredService<AiClientsViewModel>();
        Text = App.Current.Text;
        InitializeComponent();
    }

    public AiClientsViewModel ViewModel { get; }

    public UiText Text { get; }

    private void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.RefreshClients();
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
