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

public sealed partial class WebMcpSettingsViewModel : ObservableObject
{
    private readonly AccountStore _accountStore;
    private readonly AppPreferencesStore _preferencesStore;
    private readonly WebMcpBridgeManager _webMcpManager;
    private readonly WebMcpTokenStore _tokenStore;
    private readonly WebMcpClientProfileStore _profileStore;
    private readonly UiText _text;

    public WebMcpSettingsViewModel(
        AccountStore accountStore,
        AppPreferencesStore preferencesStore,
        WebMcpBridgeManager webMcpManager,
        WebMcpTokenStore tokenStore,
        WebMcpClientProfileStore profileStore,
        UiText text)
    {
        _accountStore = accountStore ?? throw new ArgumentNullException(nameof(accountStore));
        _preferencesStore = preferencesStore ?? throw new ArgumentNullException(nameof(preferencesStore));
        _webMcpManager = webMcpManager ?? throw new ArgumentNullException(nameof(webMcpManager));
        _tokenStore = tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));
        _profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
        _text = text ?? throw new ArgumentNullException(nameof(text));

        RefreshState();
    }

    public ObservableCollection<WebAccessProfileItem> WebProfiles { get; } = [];

    public ObservableCollection<WebScopeAccountOption> AvailableScopeAccounts { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPortEditable))]
    public partial bool IsEnabled { get; set; }

    public bool IsPortEditable => !IsEnabled;

    [ObservableProperty]
    public partial double Port { get; set; } = AppPreferencesStore.DefaultWebMcpPort;

    [ObservableProperty]
    public partial string PublicBaseUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusLabel { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EndpointUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MaskedToken { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string OpenAiTunnelCommand { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CloudflareTunnelCommand { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewProfileName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int SelectedScopeAccountIndex { get; set; }

    [ObservableProperty]
    public partial Visibility NoWebProfilesVisibility { get; set; } = Visibility.Visible;

    partial void OnPortChanged(double value)
    {
        if (IsEnabled
            || double.IsNaN(value)
            || value < AppPreferencesStore.MinWebMcpPort
            || value > AppPreferencesStore.MaxWebMcpPort)
        {
            return;
        }

        int port = AppPreferencesStore.NormalizeWebMcpPort((int)Math.Round(value));
        EndpointUrl = WebMcpCommandBuilder.BuildPublicMcpUrl(PublicBaseUrl, port);
        OpenAiTunnelCommand = WebMcpCommandBuilder.BuildOpenAiTunnelCommand(port);
        CloudflareTunnelCommand = WebMcpCommandBuilder.BuildCloudflareTunnelCommand(port);
    }

    public void RefreshState()
    {
        AppPreferences prefs = _preferencesStore.Load();
        int port = _webMcpManager.IsRunning ? _webMcpManager.ActivePort : prefs.EffectiveWebMcpPort;
        string? existingToken = _tokenStore.TryGetExistingToken();

        IsEnabled = _webMcpManager.IsRunning;
        Port = port;
        PublicBaseUrl = prefs.WebMcpPublicBaseUrl ?? string.Empty;
        EndpointUrl = WebMcpCommandBuilder.BuildPublicMcpUrl(prefs.WebMcpPublicBaseUrl, port);
        MaskedToken = MaskToken(existingToken);
        OpenAiTunnelCommand = WebMcpCommandBuilder.BuildOpenAiTunnelCommand(port);
        CloudflareTunnelCommand = WebMcpCommandBuilder.BuildCloudflareTunnelCommand(port);
        StatusLabel = _webMcpManager.IsRunning
            ? AppLocalization.Format("AiPage_WebStatusRunning", EndpointUrl)
            : AppLocalization.Get("AiPage_WebStatusStopped");
    }

    public async Task RefreshProfilesAsync(Action<InfoBarSeverity, string, string> notifyStatus)
    {
        ArgumentNullException.ThrowIfNull(notifyStatus);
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
            notifyStatus(InfoBarSeverity.Error, AppLocalization.Get("AiPage_WebUsersHeader"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task SetEnabledAsync(bool enable, Action<InfoBarSeverity, string, string> notifyStatus)
    {
        ArgumentNullException.ThrowIfNull(notifyStatus);
        try
        {
            int port = double.IsNaN(Port)
                ? AppPreferencesStore.DefaultWebMcpPort
                : AppPreferencesStore.NormalizeWebMcpPort((int)Math.Round(Port));

            AppPreferences current = _preferencesStore.Load();
            if (enable)
            {
                (bool succeeded, string message) = await _webMcpManager.StartAsync(port);
                _preferencesStore.Save(current with { WebMcpEnabled = succeeded, WebMcpPort = port });
                RefreshState();
                App.Current.RefreshShellStatus();
                notifyStatus(
                    succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
                    AppLocalization.Get("AiPage_WebCardHeader"),
                    message);
            }
            else
            {
                _webMcpManager.Stop();
                _preferencesStore.Save(current with { WebMcpEnabled = false, WebMcpPort = port });
                RefreshState();
                App.Current.RefreshShellStatus();
                notifyStatus(
                    InfoBarSeverity.Informational,
                    AppLocalization.Get("AiPage_WebCardHeader"),
                    AppLocalization.Get("WebMcp_StoppedMsg"));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            RefreshState();
            notifyStatus(InfoBarSeverity.Error, AppLocalization.Get("AiPage_WebCardHeader"), HumanErrorMapper.Map(ex));
        }
    }

    public void SavePublicBaseUrl(Action<InfoBarSeverity, string, string> notifyStatus)
    {
        ArgumentNullException.ThrowIfNull(notifyStatus);
        try
        {
            string trimmed = PublicBaseUrl.Trim();
            string? normalized = null;
            if (!string.IsNullOrEmpty(trimmed))
            {
                if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri)
                    || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                    || !string.IsNullOrEmpty(uri.UserInfo)
                    || string.IsNullOrWhiteSpace(uri.Host))
                {
                    notifyStatus(
                        InfoBarSeverity.Warning,
                        AppLocalization.Get("AiPage_WebPublicUrlHeader"),
                        AppLocalization.Get("AiPage_WebPublicUrlInvalidMsg"));
                    return;
                }

                normalized = uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
            }

            AppPreferences current = _preferencesStore.Load();
            _preferencesStore.Save(current with { WebMcpPublicBaseUrl = normalized });
            RefreshState();
            notifyStatus(
                InfoBarSeverity.Success,
                AppLocalization.Get("AiPage_WebPublicUrlHeader"),
                AppLocalization.Get("AiPage_WebPublicUrlSavedMsg"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            notifyStatus(InfoBarSeverity.Error, AppLocalization.Get("AiPage_WebPublicUrlHeader"), HumanErrorMapper.Map(ex));
        }
    }

    public string BuildStreamableHttpJsonOnDemand()
    {
        int port = _webMcpManager.IsRunning
            ? _webMcpManager.ActivePort
            : AppPreferencesStore.NormalizeWebMcpPort((int)Math.Round(Port));
        string token = _webMcpManager.GetOrCreateBearerToken();
        MaskedToken = MaskToken(token);
        return WebMcpCommandBuilder.BuildStreamableHttpJsonSnippet(port, token);
    }

    public string GetOrCreateMasterToken()
    {
        string token = _webMcpManager.GetOrCreateBearerToken();
        MaskedToken = MaskToken(token);
        return token;
    }

    public void RotateMasterToken(Action<InfoBarSeverity, string, string> notifyStatus)
    {
        ArgumentNullException.ThrowIfNull(notifyStatus);
        try
        {
            _ = _webMcpManager.RotateBearerToken();
            RefreshState();
            notifyStatus(
                InfoBarSeverity.Success,
                AppLocalization.Get("AiPage_WebTokenHeader"),
                AppLocalization.Get("AiPage_WebTokenRotatedMsg"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            notifyStatus(InfoBarSeverity.Error, AppLocalization.Get("AiPage_WebTokenHeader"), HumanErrorMapper.Map(ex));
        }
    }

    public async Task CreateProfileAsync(Action<InfoBarSeverity, string, string> notifyStatus)
    {
        ArgumentNullException.ThrowIfNull(notifyStatus);
        try
        {
            if (SelectedScopeAccountIndex < 0 || SelectedScopeAccountIndex >= AvailableScopeAccounts.Count)
            {
                notifyStatus(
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
            await RefreshProfilesAsync(notifyStatus);
            TryCopyToClipboard(accessCode);

            notifyStatus(
                InfoBarSeverity.Success,
                AppLocalization.Get("AiPage_WebUsersHeader"),
                AppLocalization.Format("AiPage_WebUserCreatedMsg", profile.Name));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            notifyStatus(InfoBarSeverity.Error, AppLocalization.Get("AiPage_WebUsersHeader"), HumanErrorMapper.Map(ex));
        }
    }

    public string? GetProfileCode(WebAccessProfileItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return _profileStore.GetAccessCode(item.Id);
    }

    public async Task<string?> RotateProfileCodeAsync(WebAccessProfileItem item, Action<InfoBarSeverity, string, string> notifyStatus)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(notifyStatus);
        try
        {
            string code = _profileStore.RotateAccessCode(item.Id);
            await RefreshProfilesAsync(notifyStatus);
            return code;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            notifyStatus(InfoBarSeverity.Error, item.Name, HumanErrorMapper.Map(ex));
            return null;
        }
    }

    public async Task ToggleProfileEnabledAsync(WebAccessProfileItem item, Action<InfoBarSeverity, string, string> notifyStatus)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(notifyStatus);
        try
        {
            _ = _profileStore.SetEnabled(item.Id, !item.IsEnabled);
            await RefreshProfilesAsync(notifyStatus);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            notifyStatus(InfoBarSeverity.Error, item.Name, HumanErrorMapper.Map(ex));
        }
    }

    public async Task DeleteProfileAsync(WebAccessProfileItem item, Action<InfoBarSeverity, string, string> notifyStatus)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(notifyStatus);
        try
        {
            _ = _profileStore.DeleteProfile(item.Id);
            await RefreshProfilesAsync(notifyStatus);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            notifyStatus(InfoBarSeverity.Error, item.Name, HumanErrorMapper.Map(ex));
        }
    }

    private static string MaskToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length <= 14)
        {
            return "••••••••••••••••";
        }

        return $"{token[..9]}••••••••••••{token[^4..]}";
    }

    private static void TryCopyToClipboard(string content)
    {
        try
        {
            DataPackage pkg = new();
            pkg.SetText(content);
            Clipboard.SetContent(pkg);
        }
        catch (COMException ex)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }
}
