using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Controls;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Autodiscover;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.App.ViewModels;

public sealed partial class AccountWizardViewModel : ObservableObject, IDisposable
{
    private readonly MailAutodiscoverService _autodiscover;
    private readonly IMailConnectionProbe _probe;
    private readonly AccountStore _accountStore;

    private string? _editingAccountId;
    private bool _editingIsDefault;
    private bool _editingIsEnabled = true;
    private AccountPermissions? _editingPermissions;
    private bool _isPopulatingFields;
    private bool _isSyncingPortSecurity;
    private CancellationTokenSource? _activeOperationCts;
    private bool _disposed;

    public AccountWizardViewModel(
        MailAutodiscoverService autodiscover,
        IMailConnectionProbe probe,
        AccountStore accountStore)
    {
        _autodiscover = autodiscover ?? throw new ArgumentNullException(nameof(autodiscover));
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _accountStore = accountStore ?? throw new ArgumentNullException(nameof(accountStore));
        DialogTitle = AppLocalization.Get("Wizard_AddTitle");
    }

    public bool IsEditMode => !string.IsNullOrWhiteSpace(_editingAccountId);
    public bool IsNotBusy => !IsBusy;

    [ObservableProperty] public partial string DialogTitle { get; set; } = string.Empty;
    [ObservableProperty] public partial string EmailAddress { get; set; } = string.Empty;
    [ObservableProperty] public partial string Password { get; set; } = string.Empty;
    [ObservableProperty] public partial string DisplayName { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsManualExpanded { get; set; }
    [ObservableProperty] public partial string Domain { get; set; } = string.Empty;
    [ObservableProperty] public partial string Username { get; set; } = string.Empty;
    [ObservableProperty] public partial string ImapHost { get; set; } = string.Empty;
    [ObservableProperty] public partial double ImapPort { get; set; } = 993;
    [ObservableProperty] public partial int ImapSecurityIndex { get; set; }
    [ObservableProperty] public partial string SmtpHost { get; set; } = string.Empty;
    [ObservableProperty] public partial double SmtpPort { get; set; } = 465;
    [ObservableProperty] public partial int SmtpSecurityIndex { get; set; }
    [ObservableProperty] public partial string WebmailUrl { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty] public partial string ProgressMessage { get; set; } = string.Empty;
    [ObservableProperty] public partial bool IsFeedbackOpen { get; set; }
    [ObservableProperty] public partial string FeedbackTitle { get; set; } = string.Empty;
    [ObservableProperty] public partial string FeedbackMessage { get; set; } = string.Empty;
    [ObservableProperty] public partial InfoBarSeverity FeedbackSeverity { get; set; } = InfoBarSeverity.Informational;
    [ObservableProperty] public partial bool IsConnectionVerified { get; set; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CancelActiveOperation();
    }

    public void CancelActiveOperation()
    {
        CancellationTokenSource? cts = Interlocked.Exchange(ref _activeOperationCts, null);
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        finally
        {
            cts.Dispose();
        }
    }

    public void LoadForEdit(MailAccount existing)
    {
        ArgumentNullException.ThrowIfNull(existing);
        _isPopulatingFields = true;
        try
        {
            _editingAccountId = existing.Id;
            _editingIsDefault = existing.IsDefault;
            _editingIsEnabled = existing.IsEnabled;
            _editingPermissions = existing.EffectivePermissions;
            DialogTitle = AppLocalization.Format("Wizard_EditTitle", existing.EmailAddress);
            EmailAddress = existing.EmailAddress;
            DisplayName = existing.DisplayName;
            Domain = existing.Domain;
            Username = existing.Username;
            ImapHost = existing.Imap.Host;
            ImapPort = existing.Imap.Port;
            ImapSecurityIndex = existing.Imap.Security == MailSecurityMode.SslTls ? 0 : 1;
            SmtpHost = existing.Smtp.Host;
            SmtpPort = existing.Smtp.Port;
            SmtpSecurityIndex = existing.Smtp.Security == MailSecurityMode.SslTls ? 0 : 1;
            WebmailUrl = existing.WebmailUrl ?? string.Empty;
            IsManualExpanded = true;
            IsConnectionVerified = true;
        }
        finally
        {
            _isPopulatingFields = false;
        }
    }

    partial void OnEmailAddressChanged(string value) => InvalidateVerificationIfUserEdit();
    partial void OnPasswordChanged(string value) => InvalidateVerificationIfUserEdit();
    partial void OnUsernameChanged(string value) => InvalidateVerificationIfUserEdit();
    partial void OnImapHostChanged(string value) => InvalidateVerificationIfUserEdit();

    partial void OnImapPortChanged(double value)
    {
        InvalidateVerificationIfUserEdit();
        SyncSecurityFromStandardPort(value, sslPort: 993, startTlsPort: 143, idx => ImapSecurityIndex = idx);
    }

    partial void OnImapSecurityIndexChanged(int value)
    {
        InvalidateVerificationIfUserEdit();
        SyncStandardPortFromSecurity(value, ImapPort, sslPort: 993, startTlsPort: 143, port => ImapPort = port);
    }

    partial void OnSmtpHostChanged(string value) => InvalidateVerificationIfUserEdit();

    partial void OnSmtpPortChanged(double value)
    {
        InvalidateVerificationIfUserEdit();
        SyncSecurityFromStandardPort(value, sslPort: 465, startTlsPort: 587, idx => SmtpSecurityIndex = idx);
    }

    partial void OnSmtpSecurityIndexChanged(int value)
    {
        InvalidateVerificationIfUserEdit();
        SyncStandardPortFromSecurity(value, SmtpPort, sslPort: 465, startTlsPort: 587, port => SmtpPort = port);
    }

    public async Task<bool> RunAutodiscoverAsync()
    {
        if (IsBusy)
        {
            return false;
        }

        if (!MailAutodiscoverService.TrySplitEmail(EmailAddress, out string email, out _, out string dom))
        {
            ShowFeedback(InfoBarSeverity.Warning, AppLocalization.Get("Wizard_ErrEmailTitle"), AppLocalization.Get("Discover_InvalidEmail"));
            return false;
        }

        string? effectivePassword = await ResolveEffectivePasswordAsync();
        if (string.IsNullOrEmpty(effectivePassword))
        {
            ShowFeedback(InfoBarSeverity.Warning, AppLocalization.Get("Wizard_ErrPasswordTitle"), AppLocalization.Get("Discover_MissingPassword"));
            return false;
        }

        Domain = dom;
        if (string.IsNullOrWhiteSpace(Username))
        {
            Username = email;
        }

        IsBusy = true;
        IsFeedbackOpen = false;
        ProgressMessage = AppLocalization.Get("Wizard_ProgressDiscovering");
        CancellationToken ct = ResetOperationToken();

        try
        {
            Progress<AutodiscoverProgress> progress = new(p => ProgressMessage = p.Message);
            AutodiscoverResult result = await _autodiscover.DiscoverAndVerifyAsync(
                new AutodiscoverRequest(email, effectivePassword, UseIspdbFallback: true),
                progress,
                ct);

            ApplyAutodiscoverResult(result);
            IsConnectionVerified = result.Succeeded;
            if (!result.Succeeded)
            {
                IsManualExpanded = true;
                ShowFeedback(InfoBarSeverity.Warning, AppLocalization.Get("Wizard_ErrManualNeededTitle"), result.Message);
                return false;
            }

            ShowFeedback(InfoBarSeverity.Success, AppLocalization.Get("Wizard_OkDetectedTitle"), result.Message);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            IsManualExpanded = true;
            ShowFeedback(InfoBarSeverity.Error, AppLocalization.Get("Wizard_ErrTestTitle"), HumanErrorMapper.Map(ex));
            return false;
        }
        finally
        {
            IsBusy = false;
            ProgressMessage = string.Empty;
        }
    }

    public async Task<bool> TestManualConnectionAsync()
    {
        if (IsBusy)
        {
            return false;
        }

        if (!ValidateManualFields(out ServerEndpoint? imap, out ServerEndpoint? smtp, out string? error))
        {
            ShowFeedback(InfoBarSeverity.Warning, AppLocalization.Get("Wizard_ErrIncompleteTitle"), error!);
            return false;
        }

        string? effectivePassword = await ResolveEffectivePasswordAsync();
        if (string.IsNullOrEmpty(effectivePassword))
        {
            ShowFeedback(InfoBarSeverity.Warning, AppLocalization.Get("Wizard_ErrPasswordTitle"), AppLocalization.Get("Discover_MissingPassword"));
            return false;
        }

        IsBusy = true;
        ProgressMessage = AppLocalization.Get("Wizard_ProgressTesting");
        CancellationToken ct = ResetOperationToken();
        try
        {
            ConnectionTestResult result = await _probe.TestCredentialsAsync(imap!, smtp!, Username.Trim(), effectivePassword, ct);
            IsConnectionVerified = result.Succeeded;
            ShowFeedback(
                result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
                AppLocalization.Get(result.Succeeded ? "Wizard_OkTestTitle" : "Wizard_ErrTestTitle"),
                result.Message);
            return result.Succeeded;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            ShowFeedback(InfoBarSeverity.Error, AppLocalization.Get("Wizard_ErrTestTitle"), HumanErrorMapper.Map(ex));
            return false;
        }
        finally
        {
            IsBusy = false;
            ProgressMessage = string.Empty;
        }
    }

    public async Task<bool> SaveAccountAsync()
    {
        if (IsBusy)
        {
            return false;
        }

        if (!ValidateManualFields(out ServerEndpoint? imap, out ServerEndpoint? smtp, out string? error))
        {
            IsManualExpanded = true;
            ShowFeedback(InfoBarSeverity.Warning, AppLocalization.Get("Wizard_ErrReviewTitle"), error!);
            return false;
        }

        if (!IsEditMode && string.IsNullOrEmpty(Password))
        {
            ShowFeedback(InfoBarSeverity.Warning, AppLocalization.Get("Wizard_ErrPasswordTitle"), AppLocalization.Get("Discover_MissingPassword"));
            return false;
        }

        string? normalizedWebmail = null;
        if (!string.IsNullOrWhiteSpace(WebmailUrl))
        {
            WebmailUrlValidationResult webmailValidation = WebmailUrlValidator.Validate(WebmailUrl, allowPrivateHosts: true);
            if (!webmailValidation.IsValid || webmailValidation.NormalizedUri is null)
            {
                IsManualExpanded = true;
                ShowFeedback(InfoBarSeverity.Warning, AppLocalization.Get("Accounts_StatusWebmailInvalidTitle"), webmailValidation.ErrorMessage!);
                return false;
            }

            normalizedWebmail = webmailValidation.NormalizedUri.AbsoluteUri;
        }

        if (!IsConnectionVerified && !await TestManualConnectionAsync())
        {
            return false;
        }

        try
        {
            string accountId = _editingAccountId ?? AccountStore.GenerateAccountId(EmailAddress);
            MailAccount account = new(
                Id: accountId,
                DisplayName: DisplayName.Trim(),
                EmailAddress: EmailAddress.Trim(),
                Domain: Domain.Trim().ToLowerInvariant(),
                Username: Username.Trim(),
                Imap: imap!,
                Smtp: smtp!,
                WebmailUrl: normalizedWebmail,
                IsDefault: _editingIsDefault,
                IsEnabled: _editingIsEnabled,
                Permissions: _editingPermissions ?? new AccountPermissions());

            await _accountStore.SaveAsync(account, string.IsNullOrEmpty(Password) ? null : Password);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ShowFeedback(InfoBarSeverity.Error, AppLocalization.Get("Wizard_ErrReviewTitle"), HumanErrorMapper.Map(ex));
            return false;
        }
    }

    private CancellationToken ResetOperationToken()
    {
        CancelActiveOperation();
        CancellationTokenSource next = new();
        _activeOperationCts = next;
        return next.Token;
    }

    private void ApplyAutodiscoverResult(AutodiscoverResult result)
    {
        _isPopulatingFields = true;
        try
        {
            if (result.Imap is not null)
            {
                ImapHost = result.Imap.Host;
                ImapPort = result.Imap.Port;
                ImapSecurityIndex = result.Imap.Security == MailSecurityMode.SslTls ? 0 : 1;
            }

            if (result.Smtp is not null)
            {
                SmtpHost = result.Smtp.Host;
                SmtpPort = result.Smtp.Port;
                SmtpSecurityIndex = result.Smtp.Security == MailSecurityMode.SslTls ? 0 : 1;
            }

            if (!string.IsNullOrWhiteSpace(result.Username))
            {
                Username = result.Username;
            }

            if (!string.IsNullOrWhiteSpace(result.WebmailUrl))
            {
                WebmailUrl = result.WebmailUrl;
            }
        }
        finally
        {
            _isPopulatingFields = false;
        }
    }

    private void InvalidateVerificationIfUserEdit()
    {
        if (!_isPopulatingFields)
        {
            IsConnectionVerified = false;
        }
    }

    private void SyncSecurityFromStandardPort(double portValue, int sslPort, int startTlsPort, Action<int> setSecurityIndex)
    {
        if (_isPopulatingFields || _isSyncingPortSecurity || double.IsNaN(portValue))
        {
            return;
        }

        int port = (int)Math.Round(portValue);
        if (port != sslPort && port != startTlsPort)
        {
            return;
        }

        _isSyncingPortSecurity = true;
        try
        {
            setSecurityIndex(port == sslPort ? 0 : 1);
        }
        finally
        {
            _isSyncingPortSecurity = false;
        }
    }

    private void SyncStandardPortFromSecurity(int securityIndex, double currentPortValue, int sslPort, int startTlsPort, Action<double> setPort)
    {
        if (_isPopulatingFields || _isSyncingPortSecurity || double.IsNaN(currentPortValue))
        {
            return;
        }

        int currentPort = (int)Math.Round(currentPortValue);
        if (securityIndex == 0 && currentPort == startTlsPort)
        {
            _isSyncingPortSecurity = true;
            try
            {
                setPort(sslPort);
            }
            finally
            {
                _isSyncingPortSecurity = false;
            }
        }
        else if (securityIndex == 1 && currentPort == sslPort)
        {
            _isSyncingPortSecurity = true;
            try
            {
                setPort(startTlsPort);
            }
            finally
            {
                _isSyncingPortSecurity = false;
            }
        }
    }

    private async Task<string?> ResolveEffectivePasswordAsync()
    {
        if (!string.IsNullOrEmpty(Password))
        {
            return Password;
        }

        return !string.IsNullOrWhiteSpace(_editingAccountId)
            ? await _accountStore.GetPasswordAsync(_editingAccountId)
            : null;
    }

    private bool ValidateManualFields(out ServerEndpoint? imap, out ServerEndpoint? smtp, out string? error)
    {
        imap = null;
        smtp = null;
        error = null;

        if (!MailAutodiscoverService.TrySplitEmail(EmailAddress, out string email, out _, out string dom))
        {
            error = AppLocalization.Get("Discover_InvalidEmail");
            return false;
        }

        if (string.IsNullOrWhiteSpace(Domain)) { Domain = dom; }
        if (string.IsNullOrWhiteSpace(Username)) { Username = email; }

        if (string.IsNullOrWhiteSpace(ImapHost) || string.IsNullOrWhiteSpace(SmtpHost))
        {
            error = AppLocalization.Get("Wizard_ErrServersMissing");
            return false;
        }

        int imapPort = (int)Math.Round(ImapPort);
        int smtpPort = (int)Math.Round(SmtpPort);
        if (imapPort is < 1 or > 65535 || smtpPort is < 1 or > 65535)
        {
            error = AppLocalization.Get("Wizard_ErrPortsRange");
            return false;
        }

        imap = new ServerEndpoint(ImapHost.Trim(), imapPort, ImapSecurityIndex == 0 ? MailSecurityMode.SslTls : MailSecurityMode.StartTls);
        smtp = new ServerEndpoint(SmtpHost.Trim(), smtpPort, SmtpSecurityIndex == 0 ? MailSecurityMode.SslTls : MailSecurityMode.StartTls);
        return true;
    }

    private void ShowFeedback(InfoBarSeverity severity, string title, string message)
    {
        FeedbackSeverity = severity;
        FeedbackTitle = title;
        FeedbackMessage = message;
        IsFeedbackOpen = true;
    }
}
