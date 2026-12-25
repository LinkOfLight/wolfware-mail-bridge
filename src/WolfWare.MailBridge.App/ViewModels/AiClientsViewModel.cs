using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using WolfWare.MailBridge.App.Platform;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.AiClients;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.App.ViewModels;

public sealed record WebScopeAccountOption(string? AccountId, string Label);

public sealed class WebAccessProfileItem
{
    public WebAccessProfileItem(WebMcpAccessProfile profile, string scopeSummary, UiText text)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Text = text ?? throw new ArgumentNullException(nameof(text));
        Id = profile.Id;
        Name = profile.Name;
        IsEnabled = profile.IsEnabled;
        string status = AppLocalization.Get(profile.IsEnabled ? "AiPage_WebUserStatusActive" : "AiPage_WebUserStatusPaused");
        Subtitle = $"{scopeSummary} · {status}";
        ToggleLabel = AppLocalization.Get(profile.IsEnabled ? "AiPage_WebUserPauseBtn" : "AiPage_WebUserResumeBtn");
    }

    public UiText Text { get; }
    public string Id { get; }
    public string Name { get; }
    public bool IsEnabled { get; }
    public string Subtitle { get; }
    public string ToggleLabel { get; }
}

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
    private readonly AccountStore _accountStore;
    private readonly AppPreferencesStore _preferencesStore;
    private readonly WebMcpBridgeManager _webMcpManager;
    private readonly WebMcpClientProfileStore _profileStore;
    private readonly UiText _text;
    private bool _disposed;

    public AiClientsViewModel(
        AiClientConfigManager configManager,
        AccountStore accountStore,
        AppPreferencesStore preferencesStore,
        WebMcpBridgeManager webMcpManager,
        WebMcpClientProfileStore profileStore,
        UiText text)
    {
        _configManager = configManager ?? throw new ArgumentNullException(nameof(configManager));
        _accountStore = accountStore ?? throw new ArgumentNullException(nameof(accountStore));
        _preferencesStore = preferencesStore ?? throw new ArgumentNullException(nameof(preferencesStore));
        _webMcpManager = webMcpManager ?? throw new ArgumentNullException(nameof(webMcpManager));
        _profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
        _text = text ?? throw new ArgumentNullException(nameof(text));
        UniversalJsonSnippet = AiClientSnippetGenerator.BuildUniversalJsonSnippet(_configManager.McpCommand);
        TomlSnippet = AiClientSnippetGenerator.BuildTomlSnippet(_configManager.McpCommand);
        StdioCommand = AiClientSnippetGenerator.BuildStdioCommand(_configManager.McpCommand);

        RefreshWebMcpState();
        RefreshLocalizedPrompts();

        AppLocalization.LanguageChanged += OnLanguageChanged;
    }

    public ObservableCollection<AiClientCardItem> Clients { get; } = [];

    public ObservableCollection<WebAccessProfileItem> WebProfiles { get; } = [];

    public ObservableCollection<WebScopeAccountOption> AvailableScopeAccounts { get; } = [];

    public string UniversalJsonSnippet { get; }

    public string TomlSnippet { get; }

    public string StdioCommand { get; }

    [ObservableProperty]
    public partial string WebMcpPublicBaseUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewProfileName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int SelectedScopeAccountIndex { get; set; }

    [ObservableProperty]
    public partial Visibility NoWebProfilesVisibility { get; set; } = Visibility.Visible;

    [ObservableProperty]
    public partial bool IsWebMcpEnabled { get; set; }

    [ObservableProperty]
    public partial double WebMcpPort { get; set; } = AppPreferencesStore.DefaultWebMcpPort;

    partial void OnWebMcpPortChanged(double value)
    {
        if (double.IsNaN(value) || value < AppPreferencesStore.MinWebMcpPort || value > AppPreferencesStore.MaxWebMcpPort)
        {
            return;
        }

        int port = AppPreferencesStore.NormalizeWebMcpPort((int)Math.Round(value));
        string token = _webMcpManager.GetOrCreateBearerToken();
        WebMcpEndpointUrl = WebMcpCommandBuilder.BuildLocalEndpointUrl(port);
        OpenAiTunnelCommand = WebMcpCommandBuilder.BuildOpenAiTunnelCommand(port);
        CloudflareTunnelCommand = WebMcpCommandBuilder.BuildCloudflareTunnelCommand(port);
        StreamableHttpJsonSnippet = WebMcpCommandBuilder.BuildStreamableHttpJsonSnippet(port, token);
    }

    [ObservableProperty]
    public partial string WebMcpStatusLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string WebMcpEndpointUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string WebMcpMaskedToken { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string OpenAiTunnelCommand { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CloudflareTunnelCommand { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StreamableHttpJsonSnippet { get; set; } = string.Empty;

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

    public void RefreshWebMcpState()
    {
        AppPreferences prefs = _preferencesStore.Load();
        int port = _webMcpManager.IsRunning ? _webMcpManager.ActivePort : prefs.EffectiveWebMcpPort;
        string token = _webMcpManager.GetOrCreateBearerToken();

        IsWebMcpEnabled = _webMcpManager.IsRunning;
        WebMcpPort = port;
        WebMcpPublicBaseUrl = prefs.WebMcpPublicBaseUrl ?? string.Empty;
        WebMcpEndpointUrl = WebMcpCommandBuilder.BuildPublicMcpUrl(prefs.WebMcpPublicBaseUrl, port);
        WebMcpMaskedToken = MaskToken(token);
        OpenAiTunnelCommand = WebMcpCommandBuilder.BuildOpenAiTunnelCommand(port);
        CloudflareTunnelCommand = WebMcpCommandBuilder.BuildCloudflareTunnelCommand(port);
        StreamableHttpJsonSnippet = WebMcpCommandBuilder.BuildStreamableHttpJsonSnippet(port, token);
        WebMcpStatusLabel = _webMcpManager.IsRunning
            ? AppLocalization.Format("AiPage_WebStatusRunning", WebMcpEndpointUrl)
            : AppLocalization.Get("AiPage_WebStatusStopped");
    }

    public async Task RefreshWebProfilesAsync()
    {
        try
        {
            IReadOnlyList<MailAccount> accounts = await _accountStore.GetAllAsync();
            Dictionary<string, string> accountLabels = accounts.ToDictionary(
                a => a.Id,
                a => a.FriendlyLabel,
                StringComparer.OrdinalIgnoreCase);

            AvailableScopeAccounts.Clear();
            foreach (MailAccount account in accounts)
            {
                AvailableScopeAccounts.Add(new WebScopeAccountOption(account.Id, account.FriendlyLabel));
            }

            AvailableScopeAccounts.Add(new WebScopeAccountOption(null, AppLocalization.Get("AiPage_WebUserAllAccounts")));
            if (SelectedScopeAccountIndex < 0 || SelectedScopeAccountIndex >= AvailableScopeAccounts.Count)
            {
                SelectedScopeAccountIndex = 0;
            }

            IReadOnlyList<WebMcpAccessProfile> profiles = _profileStore.GetAll();
            WebProfiles.Clear();
            foreach (WebMcpAccessProfile profile in profiles)
            {
                string scopeSummary = profile.AllowAllAccounts
                    ? AppLocalization.Get("AiPage_WebUserScopeAll")
                    : string.Join(", ", profile.AllowedAccountIds.Select(id =>
                        accountLabels.TryGetValue(id, out string? label) ? label : id));
                WebProfiles.Add(new WebAccessProfileItem(profile, scopeSummary, _text));
            }

            NoWebProfilesVisibility = WebProfiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("AiPage_WebUsersHeader"), HumanErrorMapper.Map(ex));
        }
    }

    public void SavePublicBaseUrl()
    {
        try
        {
            string trimmed = WebMcpPublicBaseUrl.Trim();
            string? normalized = null;
            if (!string.IsNullOrEmpty(trimmed))
            {
                if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri)
                    || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                    || !string.IsNullOrEmpty(uri.UserInfo)
                    || string.IsNullOrWhiteSpace(uri.Host))
                {
                    ShowStatus(
                        InfoBarSeverity.Warning,
                        AppLocalization.Get("AiPage_WebPublicUrlHeader"),
                        AppLocalization.Get("AiPage_WebPublicUrlInvalidMsg"));
                    return;
                }

                normalized = uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
            }

            AppPreferences current = _preferencesStore.Load();
            _preferencesStore.Save(current with { WebMcpPublicBaseUrl = normalized });
            RefreshWebMcpState();
            ShowStatus(
                InfoBarSeverity.Success,
                AppLocalization.Get("AiPage_WebPublicUrlHeader"),
                AppLocalization.Get("AiPage_WebPublicUrlSavedMsg"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("AiPage_WebPublicUrlHeader"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task CreateWebProfileAsync()
    {
        try
        {
            if (SelectedScopeAccountIndex < 0 || SelectedScopeAccountIndex >= AvailableScopeAccounts.Count)
            {
                ShowStatus(
                    InfoBarSeverity.Warning,
                    AppLocalization.Get("AiPage_WebUsersHeader"),
                    AppLocalization.Get("WebMcp_ProfileAccountRequired"));
                return;
            }

            WebScopeAccountOption selected = AvailableScopeAccounts[SelectedScopeAccountIndex];
            bool allowAll = selected.AccountId is null;
            string[] allowedIds = allowAll ? [] : [selected.AccountId!];

            (WebMcpAccessProfile profile, string accessCode) = _profileStore.CreateProfile(
                NewProfileName,
                allowedIds,
                allowAll);

            NewProfileName = string.Empty;
            await RefreshWebProfilesAsync();

            try
            {
                DataPackage pkg = new();
                pkg.SetText(accessCode);
                Clipboard.SetContent(pkg);
            }
            catch (COMException ex)
            {
                System.Diagnostics.Debug.WriteLine(ex.Message);
            }

            ShowStatus(
                InfoBarSeverity.Success,
                AppLocalization.Get("AiPage_WebUsersHeader"),
                AppLocalization.Format("AiPage_WebUserCreatedMsg", profile.Name));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("AiPage_WebUsersHeader"), HumanErrorMapper.Map(ex));
        }
    }

    public void CopyWebProfileCode(WebAccessProfileItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        string? code = _profileStore.GetAccessCode(item.Id);
        if (string.IsNullOrWhiteSpace(code))
        {
            ShowStatus(InfoBarSeverity.Warning, item.Name, AppLocalization.Get("WebMcp_ProfileNotFound"));
            return;
        }

        CopyTextToClipboard(item.Name, code);
    }

    public async Task RotateWebProfileCodeAsync(WebAccessProfileItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        try
        {
            string code = _profileStore.RotateAccessCode(item.Id);
            await RefreshWebProfilesAsync();
            CopyTextToClipboard(item.Name, code);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, item.Name, HumanErrorMapper.Map(ex));
        }
    }

    public async Task ToggleWebProfileEnabledAsync(WebAccessProfileItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        try
        {
            _ = _profileStore.SetEnabled(item.Id, !item.IsEnabled);
            await RefreshWebProfilesAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, item.Name, HumanErrorMapper.Map(ex));
        }
    }

    public async Task DeleteWebProfileAsync(WebAccessProfileItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        try
        {
            _ = _profileStore.DeleteProfile(item.Id);
            await RefreshWebProfilesAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, item.Name, HumanErrorMapper.Map(ex));
        }
    }

    public async Task SetWebMcpEnabledAsync(bool enable, double requestedPort)
    {
        try
        {
            int port = double.IsNaN(requestedPort)
                ? AppPreferencesStore.DefaultWebMcpPort
                : AppPreferencesStore.NormalizeWebMcpPort((int)Math.Round(requestedPort));

            AppPreferences current = _preferencesStore.Load();
            if (enable)
            {
                (bool succeeded, string message) = await _webMcpManager.StartAsync(port);
                _preferencesStore.Save(current with { WebMcpEnabled = succeeded, WebMcpPort = port });
                RefreshWebMcpState();
                App.Current.RefreshShellStatus();
                ShowStatus(
                    succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
                    AppLocalization.Get("AiPage_WebCardHeader"),
                    message);
            }
            else
            {
                _webMcpManager.Stop();
                _preferencesStore.Save(current with { WebMcpEnabled = false, WebMcpPort = port });
                RefreshWebMcpState();
                App.Current.RefreshShellStatus();
                ShowStatus(
                    InfoBarSeverity.Informational,
                    AppLocalization.Get("AiPage_WebCardHeader"),
                    AppLocalization.Get("WebMcp_StoppedMsg"));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            RefreshWebMcpState();
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("AiPage_WebCardHeader"), HumanErrorMapper.Map(ex));
        }
    }

    public void CopyBearerToken()
    {
        string token = _webMcpManager.GetOrCreateBearerToken();
        CopyTextToClipboard(AppLocalization.Get("AiPage_WebTokenHeader"), token);
    }

    public void RotateBearerToken()
    {
        try
        {
            _ = _webMcpManager.RotateBearerToken();
            RefreshWebMcpState();
            ShowStatus(
                InfoBarSeverity.Success,
                AppLocalization.Get("AiPage_WebTokenHeader"),
                AppLocalization.Get("AiPage_WebTokenRotatedMsg"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowStatus(InfoBarSeverity.Error, AppLocalization.Get("AiPage_WebTokenHeader"), HumanErrorMapper.Map(ex));
        }
    }

    private static string MaskToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length <= 14)
        {
            return "••••••••••••";
        }

        return $"{token[..9]}••••••••••••{token[^4..]}";
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        RefreshLocalizedPrompts();
        RefreshWebMcpState();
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
