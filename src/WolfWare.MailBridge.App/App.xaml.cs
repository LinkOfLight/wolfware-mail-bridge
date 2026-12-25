using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Windows.System.UserProfile;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.App.ViewModels;
using WolfWare.MailBridge.Core;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.App;

public sealed partial class App : Application, IDisposable
{
    private static App? _instance;

    private readonly ServiceProvider _services;
    private MainWindow? _mainWindow;
    private bool _disposed;

    public App()
    {
        InitializeComponent();
        _instance = this;
        UnhandledException += OnAppUnhandledException;

        ServiceCollection serviceCollection = new();
        serviceCollection.AddMailBridgeCore(executionOrigin: MailExecutionOrigin.DesktopApp);
        serviceCollection.AddSingleton<UiText>();
        serviceCollection.AddSingleton<DialogGate>();
        serviceCollection.AddSingleton<StartupTaskService>();
        serviceCollection.AddSingleton<WebMcpBridgeManager>();
        serviceCollection.AddSingleton<AccountsViewModel>();
        serviceCollection.AddTransient<AccountWizardViewModel>();
        serviceCollection.AddSingleton<EmailDetailPaneViewModel>();
        serviceCollection.AddSingleton<DraftEditorViewModel>();
        serviceCollection.AddSingleton<MailboxViewModel>();
        serviceCollection.AddSingleton<WebMcpSettingsViewModel>();
        serviceCollection.AddSingleton<AiClientsViewModel>();
        serviceCollection.AddSingleton<PermissionsActivityViewModel>();
        _services = serviceCollection.BuildServiceProvider();

        // Detectar idioma principal de Windows (castellano si ES; fallback automático a inglés)
        AppPreferencesStore prefsStore = _services.GetRequiredService<AppPreferencesStore>();
        AppLocalization.Configure(prefsStore.Load().Language, GetWindowsPrimaryLanguageTag());
    }

    public static new App Current => (App)Application.Current;

    public IServiceProvider Services => _services;

    public UiText Text => _services.GetRequiredService<UiText>();

    public DialogGate Dialogs => _services.GetRequiredService<DialogGate>();

    public static string? GetWindowsPrimaryLanguageTag()
    {
        try
        {
            IReadOnlyList<string> languages = GlobalizationPreferences.Languages;
            return languages.Count > 0 ? languages[0] : null;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    internal static void NotifyExternalActivation(AppActivationArguments args)
    {
        if (args.Kind != ExtendedActivationKind.StartupTask)
        {
            _instance?._mainWindow?.RestoreFromExternalActivation();
        }
    }

    public void NavigateToSection(string tag)
    {
        _mainWindow?.NavigateToSection(tag);
    }

    public void ApplyAppearance(AppBackdropPreference backdrop, AppThemePreference theme)
    {
        _mainWindow?.ApplyAppearance(backdrop, theme);
    }

    public void RefreshShellStatus()
    {
        _mainWindow?.RefreshShellStatus();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnhandledException -= OnAppUnhandledException;
        Program.DetachActivationHandler();

        if (ReferenceEquals(_instance, this))
        {
            _instance = null;
        }

        _mainWindow?.Dispose();
        _services.Dispose();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        bool startHiddenInTray = IsStartupTaskLaunch();
        _mainWindow = new MainWindow(_services, startHiddenInTray);
        _mainWindow.Closed += (_, _) => Dispose();
        if (!startHiddenInTray)
        {
            _mainWindow.Activate();
        }

        StartWebMcpIfEnabled();
    }

    private async void StartWebMcpIfEnabled()
    {
        try
        {
            AppPreferences prefs = _services.GetRequiredService<AppPreferencesStore>().Load();
            if (!prefs.WebMcpEnabled)
            {
                return;
            }

            WebMcpBridgeManager manager = _services.GetRequiredService<WebMcpBridgeManager>();
            _ = await manager.StartAsync(prefs.EffectiveWebMcpPort);
            RefreshShellStatus();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"WebMcp auto-start error: {LogScrubber.Scrub(ex.Message)}");
        }
    }

    private void OnAppUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        string scrubbed = LogScrubber.Scrub(e.Exception?.Message ?? e.Message);
        System.Diagnostics.Debug.WriteLine($"Unhandled UI exception: {scrubbed}");

        if (e.Exception is not OutOfMemoryException and not StackOverflowException)
        {
            e.Handled = true;
        }
    }

    private static bool IsStartupTaskLaunch()
    {
        try
        {
            AppActivationArguments activationArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
            return activationArgs.Kind == ExtendedActivationKind.StartupTask;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or NotSupportedException)
        {
            return false;
        }
    }
}
