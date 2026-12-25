using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using WolfWare.MailBridge.Core.AiClients;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.App.ViewModels;

public sealed partial class AiClientCardItem : ObservableObject
{
    public AiClientCardItem(AiClientStatus status)
    {
        Apply(status);
    }

    public AiClientId Id { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleActionName))]
    public partial string DisplayName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleActionName))]
    public partial string ActionLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsConnected { get; set; }

    public string AccessibleActionName => $"{ActionLabel} — {DisplayName}";

    public void Apply(AiClientStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        Id = status.Id;
        DisplayName = status.DisplayName;
        Description = $"{status.Subtitle} · {status.StatusMessage}";
        IsConnected = status.IsConnected;
        ActionLabel = AppLocalization.Get(status.IsConnected ? "AiPage_DisconnectBtn" : "AiPage_ConnectBtn");
    }
}

public sealed partial class AiClientsViewModel : ObservableObject, IDisposable
{
    private readonly AiClientConfigManager _configManager;
    private bool _disposed;

    public AiClientsViewModel(AiClientConfigManager configManager, WebMcpSettingsViewModel webMcp)
    {
        _configManager = configManager ?? throw new ArgumentNullException(nameof(configManager));
        WebMcp = webMcp ?? throw new ArgumentNullException(nameof(webMcp));
        UniversalJsonSnippet = AiClientSnippetGenerator.BuildUniversalJsonSnippet(_configManager.McpCommand);
        TomlSnippet = AiClientSnippetGenerator.BuildTomlSnippet(_configManager.McpCommand);
        StdioCommand = AiClientSnippetGenerator.BuildStdioCommand(_configManager.McpCommand);
        RefreshLocalizedPrompts();

        AppLocalization.LanguageChanged += OnLanguageChanged;
    }

    public WebMcpSettingsViewModel WebMcp { get; }

    public ObservableCollection<AiClientCardItem> Clients { get; } = [];

    public string UniversalJsonSnippet { get; }

    public string TomlSnippet { get; }

    public string StdioCommand { get; }

    [ObservableProperty]
    public partial string RecommendedPrompt { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AutonomousPrompt { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsStatusOpen { get; set; }

    [ObservableProperty]
    public partial string StatusTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial InfoBarSeverity StatusSeverity { get; set; } = InfoBarSeverity.Informational;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        AppLocalization.LanguageChanged -= OnLanguageChanged;
    }

    public void RefreshClients()
    {
        try
        {
            IReadOnlyList<AiClientStatus> statuses = _configManager.GetAllStatuses();
            Clients.Clear();
            foreach (AiClientStatus status in statuses)
            {
                Clients.Add(new AiClientCardItem(status));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("AiPage_ConfigFailedTitle"), HumanErrorMapper.Map(ex));
        }
    }

    public void ToggleConnection(AiClientCardItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        try
        {
            AiClientOperationResult result = item.IsConnected
                ? _configManager.Disconnect(item.Id)
                : _configManager.Connect(item.Id);

            RefreshClients();
            ShowStatus(
                result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
                AppLocalization.Get(result.Succeeded ? "AiPage_ConfigUpdatedTitle" : "AiPage_ConfigFailedTitle"),
                result.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("AiPage_ConfigFailedTitle"), HumanErrorMapper.Map(ex));
        }
    }

    public Task RefreshWebProfilesAsync() => WebMcp.RefreshProfilesAsync(ShowStatus);

    public Task SetWebMcpEnabledAsync(bool enable) => WebMcp.SetEnabledAsync(enable, ShowStatus);

    public void SavePublicBaseUrl() => WebMcp.SavePublicBaseUrl(ShowStatus);

    public void CopyBearerToken() =>
        CopyTextToClipboard(AppLocalization.Get("AiPage_WebTokenHeader"), WebMcp.GetOrCreateMasterToken());

    public void CopyStreamableHttpJson() =>
        CopyTextToClipboard(AppLocalization.Get("AiPage_WebHttpJsonHeader"), WebMcp.BuildStreamableHttpJsonOnDemand());

    public void RotateBearerToken() => WebMcp.RotateMasterToken(ShowStatus);

    public Task CreateWebProfileAsync() => WebMcp.CreateProfileAsync(ShowStatus);

    public void CopyWebProfileCode(WebAccessProfileItem item)
    {
        string? code = WebMcp.GetProfileCode(item);
        if (string.IsNullOrWhiteSpace(code))
        {
            ShowStatus(InfoBarSeverity.Warning, item.Name, AppLocalization.Get("WebMcp_ProfileNotFound"));
            return;
        }

        CopyTextToClipboard(item.Name, code);
    }

    public async Task RotateWebProfileCodeAsync(WebAccessProfileItem item)
    {
        string? code = await WebMcp.RotateProfileCodeAsync(item, ShowStatus);
        if (!string.IsNullOrWhiteSpace(code))
        {
            CopyTextToClipboard(item.Name, code);
        }
    }

    public Task ToggleWebProfileEnabledAsync(WebAccessProfileItem item) => WebMcp.ToggleProfileEnabledAsync(item, ShowStatus);

    public Task DeleteWebProfileAsync(WebAccessProfileItem item) => WebMcp.DeleteProfileAsync(item, ShowStatus);

    public void CopyTextToClipboard(string label, string content)
    {
        try
        {
            DataPackage package = new();
            package.SetText(content);
            Clipboard.SetContent(package);
            ShowStatus(
                InfoBarSeverity.Success,
                AppLocalization.Get("AiPage_CopiedTitle"),
                AppLocalization.Format("AiPage_CopiedMsg", label));
        }
        catch (COMException ex)
        {
            ShowStatus(InfoBarSeverity.Warning, AppLocalization.Get("AiPage_ConfigFailedTitle"), HumanErrorMapper.Map(ex));
        }
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        RefreshLocalizedPrompts();
        WebMcp.RefreshState();
        if (Clients.Count > 0)
        {
            RefreshClients();
        }
    }

    private void RefreshLocalizedPrompts()
    {
        RecommendedPrompt = AiClientSnippetGenerator.BuildRecommendedPrompt(autonomousMode: false);
        AutonomousPrompt = AiClientSnippetGenerator.BuildRecommendedPrompt(autonomousMode: true);
    }

    private void ShowStatus(InfoBarSeverity severity, string title, string message)
    {
        StatusSeverity = severity;
        StatusTitle = title;
        StatusMessage = message;
        IsStatusOpen = true;
    }
}
