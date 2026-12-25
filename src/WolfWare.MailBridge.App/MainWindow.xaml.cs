using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;
using Windows.UI;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.App.ViewModels;
using WolfWare.MailBridge.App.Views;
using WolfWare.MailBridge.Core;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.App;

public sealed partial class MainWindow : Window, IDisposable
{
    private readonly IServiceProvider _services;
    private readonly AppPreferencesStore _preferencesStore;
    private readonly WebMcpBridgeManager _webMcpManager;
    private readonly TrayIconController _trayController;
    private bool _isExplicitExit;
    private bool _disposed;

    public MainWindow(IServiceProvider services, bool startHiddenInTray = false)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _preferencesStore = _services.GetRequiredService<AppPreferencesStore>();
        _webMcpManager = _services.GetRequiredService<WebMcpBridgeManager>();
        Text = _services.GetRequiredService<UiText>();

        InitializeComponent();
        Title = MailBridgeMetadata.ProductName;

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        ConfigureAppWindow();

        AppPreferences preferences = _preferencesStore.Load();
        ApplyAppearance(preferences.Backdrop, preferences.Theme);

        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        _trayController = new TrayIconController(
            DispatcherQueue,
            iconPath,
            AppLocalization.Get(preferences.IsAiAccessPaused ? "Tray_TooltipPaused" : "Tray_Tooltip"),
            onOpenRequested: () => DispatcherQueue.TryEnqueue(RestoreWindowFromTray),
            onRefreshRequested: () => DispatcherQueue.TryEnqueue(TriggerRefreshFromTray),
            isAiPausedProvider: () => _preferencesStore.Load().IsAiAccessPaused,
            onToggleAiPauseRequested: () => DispatcherQueue.TryEnqueue(ToggleAiKillSwitchFromTray),
            onExitRequested: () => DispatcherQueue.TryEnqueue(ExitApplication));

        _webMcpManager.StateChanged += OnWebMcpStateChanged;
        AppLocalization.LanguageChanged += OnLanguageChanged;
        Closed += OnWindowClosed;

        RefreshShellStatus();

        MainNavView.SelectedItem = AccountsNavItem;
        if (ContentFrame.CurrentSourcePageType != typeof(AccountsPage))
        {
            ContentFrame.Navigate(typeof(AccountsPage), null, new SuppressNavigationTransitionInfo());
            ContentFrame.BackStack.Clear();
        }

        if (startHiddenInTray)
        {
            AppWindow.Hide();
        }
    }

    public UiText Text { get; }

    public void ApplyAppearance(AppBackdropPreference backdrop, AppThemePreference theme)
    {
        RootGrid.RequestedTheme = theme switch
        {
            AppThemePreference.Light => ElementTheme.Light,
            AppThemePreference.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };

        SystemBackdrop = backdrop switch
        {
            AppBackdropPreference.Acrylic when DesktopAcrylicController.IsSupported() => new DesktopAcrylicBackdrop(),
            AppBackdropPreference.Mica when MicaController.IsSupported() => new MicaBackdrop { Kind = MicaKind.Base },
            _ when MicaController.IsSupported() => new MicaBackdrop { Kind = MicaKind.BaseAlt },
            _ when DesktopAcrylicController.IsSupported() => new DesktopAcrylicBackdrop(),
            _ => null,
        };

        UpdateTitleBarCaptionColors();
    }

    public void NavigateToSection(string tag)
    {
        NavigationViewItem targetItem = tag switch
        {
            "accounts" => AccountsNavItem,
            "mailbox" => MailboxNavItem,
            "ai-clients" => AiClientsNavItem,
            "permissions" => PermissionsNavItem,
            "guide" => GuideNavItem,
            "about" => AboutNavItem,
            _ => AccountsNavItem,
        };

        MainNavView.SelectedItem = targetItem;
    }

    private void ConfigureAppWindow()
    {
        AppWindow.Resize(new SizeInt32(1180, 800));

        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
            UpdateTitleBarCaptionColors();
        }

        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        if (File.Exists(iconPath))
        {
            AppWindow.SetIcon(iconPath);
        }

        AppWindow.Closing += OnAppWindowClosing;
    }

    private void UpdateTitleBarCaptionColors()
    {
        if (!AppWindowTitleBar.IsCustomizationSupported())
        {
            return;
        }

        AppWindowTitleBar titleBar = AppWindow.TitleBar;
        titleBar.ButtonBackgroundColor = Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;

        bool isDark = RootGrid.ActualTheme == ElementTheme.Dark;
        if (isDark)
        {
            titleBar.ButtonForegroundColor = Color.FromArgb(0xFF, 0xF8, 0xFA, 0xFC);
            titleBar.ButtonHoverForegroundColor = Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);
            titleBar.ButtonHoverBackgroundColor = Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF);
            titleBar.ButtonPressedForegroundColor = Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF);
            titleBar.ButtonPressedBackgroundColor = Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF);
            titleBar.ButtonInactiveForegroundColor = Color.FromArgb(0x88, 0xF8, 0xFA, 0xFC);
        }
        else
        {
            titleBar.ButtonForegroundColor = Color.FromArgb(0xFF, 0x0F, 0x17, 0x22);
            titleBar.ButtonHoverForegroundColor = Color.FromArgb(0xFF, 0x00, 0x00, 0x00);
            titleBar.ButtonHoverBackgroundColor = Color.FromArgb(0x12, 0x00, 0x00, 0x00);
            titleBar.ButtonPressedForegroundColor = Color.FromArgb(0xCC, 0x00, 0x00, 0x00);
            titleBar.ButtonPressedBackgroundColor = Color.FromArgb(0x0B, 0x00, 0x00, 0x00);
            titleBar.ButtonInactiveForegroundColor = Color.FromArgb(0x88, 0x0F, 0x17, 0x22);
        }
    }

    private void OnRootActualThemeChanged(FrameworkElement sender, object args)
    {
        UpdateTitleBarCaptionColors();
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_isExplicitExit)
        {
            return;
        }

        AppPreferences preferences = _preferencesStore.Load();
        if (preferences.MinimizeToTrayOnClose)
        {
            args.Cancel = true;
            sender.Hide();
        }
    }

    public void RestoreFromExternalActivation()
    {
        _ = DispatcherQueue.TryEnqueue(RestoreWindowFromTray);
    }

    public void RefreshShellStatus()
    {
        if (_disposed)
        {
            return;
        }

        _ = DispatcherQueue.TryEnqueue(() =>
        {
            if (_disposed)
            {
                return;
            }

            bool isPaused = _preferencesStore.Load().IsAiAccessPaused;
            bool isWebRunning = _webMcpManager.IsRunning;

            GlobalAiPausedInfoBar.IsOpen = isPaused;
            AiPausedBadge.Visibility = isPaused ? Visibility.Visible : Visibility.Collapsed;
            WebMcpRunningBadge.Visibility = isWebRunning ? Visibility.Visible : Visibility.Collapsed;
            _trayController.UpdateTooltip(AppLocalization.Get(isPaused ? "Tray_TooltipPaused" : "Tray_Tooltip"));
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _webMcpManager.StateChanged -= OnWebMcpStateChanged;
        AppLocalization.LanguageChanged -= OnLanguageChanged;
        AppWindow.Closing -= OnAppWindowClosing;
        Closed -= OnWindowClosed;
        _trayController.Dispose();
    }

    private void OnWebMcpStateChanged(object? sender, EventArgs e)
    {
        RefreshShellStatus();
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        RefreshShellStatus();
    }

    private void ToggleAiKillSwitchFromTray()
    {
        PermissionsActivityViewModel permVm = _services.GetRequiredService<PermissionsActivityViewModel>();
        permVm.ToggleAiKillSwitch();
    }

    private void OnResumeAiFromBannerClick(object sender, RoutedEventArgs e)
    {
        PermissionsActivityViewModel permVm = _services.GetRequiredService<PermissionsActivityViewModel>();
        if (permVm.IsAiAccessPaused)
        {
            permVm.ToggleAiKillSwitch();
        }
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        Dispose();
    }

    private void RestoreWindowFromTray()
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter &&
            presenter.State == OverlappedPresenterState.Minimized)
        {
            presenter.Restore();
        }

        AppWindow.Show();
        Activate();
    }

    private async void TriggerRefreshFromTray()
    {
        try
        {
            AccountsViewModel vm = _services.GetRequiredService<AccountsViewModel>();
            await vm.RefreshAllStatsAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }

    private void ExitApplication()
    {
        _isExplicitExit = true;
        Dispose();
        Close();
    }

    private void OnNavigationSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItemContainer?.Tag is not string tag)
        {
            return;
        }

        Type targetPage = tag switch
        {
            "accounts" => typeof(AccountsPage),
            "mailbox" => typeof(MailboxPage),
            "ai-clients" => typeof(AiClientsPage),
            "permissions" => typeof(PermissionsActivityPage),
            "guide" => typeof(GuidePage),
            "about" => typeof(AboutPage),
            _ => typeof(AccountsPage),
        };

        if (ContentFrame.CurrentSourcePageType != targetPage)
        {
            ContentFrame.Navigate(targetPage, null, new EntranceNavigationTransitionInfo());
            ContentFrame.BackStack.Clear();
        }
    }
}
