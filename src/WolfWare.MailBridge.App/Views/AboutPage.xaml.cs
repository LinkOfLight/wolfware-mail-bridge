using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.Core;

namespace WolfWare.MailBridge.App.Views;

public sealed partial class AboutPage : Page
{
    private static readonly Uri OfficialWebsiteUri = new(MailBridgeMetadata.OfficialWebsiteUrl);
    private static readonly Uri RepositoryUri = new("https://github.com/LinkOfLight/wolfware-mail-bridge");

    public AboutPage()
    {
        Text = App.Current.Text;
        InitializeComponent();
    }

    public UiText Text { get; }

    private void OnPageUnloaded(object sender, RoutedEventArgs e)
    {
        Bindings.StopTracking();
    }

    private async void OnOpenWebsiteClick(object sender, RoutedEventArgs e)
    {
        await LaunchExternalUriSafeAsync(OfficialWebsiteUri);
    }

    private async void OnOpenRepoClick(object sender, RoutedEventArgs e)
    {
        await LaunchExternalUriSafeAsync(RepositoryUri);
    }

    private static async Task LaunchExternalUriSafeAsync(Uri uri)
    {
        try
        {
            _ = await Launcher.LaunchUriAsync(uri);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }
}
