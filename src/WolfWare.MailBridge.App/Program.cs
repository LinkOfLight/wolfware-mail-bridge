using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace WolfWare.MailBridge.App;

public static class Program
{
    internal const string SingleInstanceKey = "WolfWareMailBridgeMain";

    private static AppInstance? _primaryInstance;

    [STAThread]
    public static int Main()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        if (DecideRedirection())
        {
            return 0;
        }

        try
        {
            Application.Start(args =>
            {
                _ = args;
                DispatcherQueueSynchronizationContext context = new(DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(context);
                _ = new App();
            });
        }
        finally
        {
            DetachActivationHandler();
        }

        return 0;
    }

    internal static void DetachActivationHandler()
    {
        if (_primaryInstance is not null)
        {
            _primaryInstance.Activated -= OnPrimaryInstanceActivated;
            _primaryInstance = null;
        }
    }

    private static bool DecideRedirection()
    {
        try
        {
            AppActivationArguments activationArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
            AppInstance keyInstance = AppInstance.FindOrRegisterForKey(SingleInstanceKey);

            if (!keyInstance.IsCurrent)
            {
                using ManualResetEventSlim redirectEvent = new(false);
                _ = Task.Run(() =>
                {
                    try
                    {
                        keyInstance.RedirectActivationToAsync(activationArgs).AsTask().GetAwaiter().GetResult();
                    }
                    catch (Exception ex) when (ex is COMException or InvalidOperationException or NotSupportedException)
                    {
                        System.Diagnostics.Debug.WriteLine(ex.Message);
                    }
                    finally
                    {
                        redirectEvent.Set();
                    }
                });

                _ = redirectEvent.Wait(TimeSpan.FromSeconds(5));
                return true;
            }

            _primaryInstance = keyInstance;
            _primaryInstance.Activated += OnPrimaryInstanceActivated;
            return false;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or NotSupportedException)
        {
            return false;
        }
    }

    private static void OnPrimaryInstanceActivated(object? sender, AppActivationArguments e)
    {
        App.NotifyExternalActivation(e);
    }
}
