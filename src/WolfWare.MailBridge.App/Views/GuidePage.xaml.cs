using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WolfWare.MailBridge.App.Platform;

namespace WolfWare.MailBridge.App.Views;

public sealed partial class GuidePage : Page
{
    public GuidePage()
    {
        Text = App.Current.Text;
        InitializeComponent();
    }

    public UiText Text { get; }

    private void OnPageUnloaded(object sender, RoutedEventArgs e)
    {
        Bindings.StopTracking();
    }

    private void OnNavigateClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string tag)
        {
            App.Current.NavigateToSection(tag);
        }
    }
}
