using System.Runtime.InteropServices;
using Windows.ApplicationModel;
using Windows.System;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.App.Platform;

public sealed record StartupTaskStatusInfo(
    bool IsSupported,
    bool IsEnabled,
    bool RequiresWindowsSettings,
    string StatusDescription);

public sealed class StartupTaskService
{
    public const string DefaultStartupTaskId = "WolfWareMailBridgeStartup";
    private static readonly Uri StartupAppsSettingsUri = new("ms-settings:startupapps");

    private readonly string _taskId;

    public StartupTaskService(string taskId = DefaultStartupTaskId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(taskId);
        _taskId = taskId;
    }

    public async Task<StartupTaskStatusInfo> GetStatusAsync()
    {
        try
        {
            StartupTask task = await StartupTask.GetAsync(_taskId);
            return MapState(task.State);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or FileNotFoundException)
        {
            return new StartupTaskStatusInfo(
                IsSupported: false,
                IsEnabled: false,
                RequiresWindowsSettings: false,
                StatusDescription: AppLocalization.Get("Startup_MsixRequired"));
        }
    }

    public async Task<StartupTaskStatusInfo> SetEnabledAsync(bool enable)
    {
        try
        {
            StartupTask task = await StartupTask.GetAsync(_taskId);
            if (!enable)
            {
                task.Disable();
                return MapState(task.State);
            }

            StartupTaskState newState = await task.RequestEnableAsync();
            return MapState(newState);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or FileNotFoundException)
        {
            return new StartupTaskStatusInfo(
                IsSupported: false,
                IsEnabled: false,
                RequiresWindowsSettings: false,
                StatusDescription: AppLocalization.Get("Startup_MsixOnly"));
        }
    }

    public static async Task<bool> OpenWindowsStartupSettingsAsync() =>
        await Launcher.LaunchUriAsync(StartupAppsSettingsUri);

    private static StartupTaskStatusInfo MapState(StartupTaskState state) =>
        state switch
        {
            StartupTaskState.Enabled => new StartupTaskStatusInfo(
                IsSupported: true,
                IsEnabled: true,
                RequiresWindowsSettings: false,
                StatusDescription: AppLocalization.Get("Startup_Enabled")),

            StartupTaskState.EnabledByPolicy => new StartupTaskStatusInfo(
                IsSupported: true,
                IsEnabled: true,
                RequiresWindowsSettings: true,
                StatusDescription: AppLocalization.Get("Startup_EnabledByPolicy")),

            StartupTaskState.Disabled => new StartupTaskStatusInfo(
                IsSupported: true,
                IsEnabled: false,
                RequiresWindowsSettings: false,
                StatusDescription: AppLocalization.Get("Startup_Disabled")),

            StartupTaskState.DisabledByUser => new StartupTaskStatusInfo(
                IsSupported: true,
                IsEnabled: false,
                RequiresWindowsSettings: true,
                StatusDescription: AppLocalization.Get("Startup_DisabledByUser")),

            StartupTaskState.DisabledByPolicy => new StartupTaskStatusInfo(
                IsSupported: true,
                IsEnabled: false,
                RequiresWindowsSettings: true,
                StatusDescription: AppLocalization.Get("Startup_DisabledByPolicy")),

            _ => new StartupTaskStatusInfo(
                IsSupported: false,
                IsEnabled: false,
                RequiresWindowsSettings: false,
                StatusDescription: AppLocalization.Get("Startup_Unknown")),
        };
}
