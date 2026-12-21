using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Controls;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Mail;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.App.ViewModels;

public sealed record DraftActionOutcome(
    bool Succeeded,
    InfoBarSeverity Severity,
    string Title,
    string Message,
    bool ShouldRefreshList);

public sealed partial class DraftEditorViewModel : ObservableObject, IDisposable
{
    private static readonly char[] AddressSeparators = [',', ';', '\n', '\r'];

    private readonly IMailComposeService _composeService;
    private uint? _editingDraftUid;
    private int _serverAttachmentsCount;
    private bool _disposed;

    public DraftEditorViewModel(IMailComposeService composeService)
    {
        _composeService = composeService ?? throw new ArgumentNullException(nameof(composeService));
        EditorTitle = AppLocalization.Get("Mailbox_NewDraft");

        AppLocalization.LanguageChanged += OnLanguageChanged;
    }

    public bool HasRecipients => SplitAddresses(To).Length > 0;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        AppLocalization.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => RefreshLocalizedLabels();

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    [ObservableProperty]
    public partial string EditorTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string To { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Cc { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Bcc { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Subject { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Body { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanDelete { get; set; }

    [ObservableProperty]
    public partial bool HasServerAttachmentsWarning { get; set; }

    [ObservableProperty]
    public partial string ServerAttachmentsWarningMessage { get; set; } = string.Empty;

    public void StartNew()
    {
        _editingDraftUid = null;
        _serverAttachmentsCount = 0;
        HasServerAttachmentsWarning = false;
        ServerAttachmentsWarningMessage = string.Empty;
        EditorTitle = AppLocalization.Get("Mailbox_DraftNewTitle");
        To = string.Empty;
        Cc = string.Empty;
        Bcc = string.Empty;
        Subject = string.Empty;
        Body = string.Empty;
        CanDelete = false;
        IsActive = true;
    }

    public void LoadDraft(EmailDetailDto detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        _editingDraftUid = detail.Uid;
        _serverAttachmentsCount = detail.Attachments.Count;
        HasServerAttachmentsWarning = _serverAttachmentsCount > 0;
        ServerAttachmentsWarningMessage = HasServerAttachmentsWarning
            ? AppLocalization.Format("Mailbox_DraftServerAttachmentsWarn", _serverAttachmentsCount)
            : string.Empty;
        EditorTitle = AppLocalization.Format("Mailbox_DraftReviewTitle", detail.Uid);
        To = string.Join(", ", detail.To);
        Cc = string.Join(", ", detail.Cc);
        Bcc = detail.Bcc is { Count: > 0 } ? string.Join(", ", detail.Bcc) : string.Empty;
        Subject = detail.Subject;
        Body = detail.PlainTextBody;
        CanDelete = true;
        IsActive = true;
    }

    public void Clear()
    {
        _editingDraftUid = null;
        _serverAttachmentsCount = 0;
        HasServerAttachmentsWarning = false;
        ServerAttachmentsWarningMessage = string.Empty;
        IsActive = false;
        CanDelete = false;
        EditorTitle = AppLocalization.Get("Mailbox_NewDraft");
        To = string.Empty;
        Cc = string.Empty;
        Bcc = string.Empty;
        Subject = string.Empty;
        Body = string.Empty;
    }

    public async Task<DraftActionOutcome> SaveAsync(string accountId, bool isDraftsFolderSelected)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        try
        {
            DraftRequest request = new(
                To: SplitAddresses(To),
                Cc: SplitAddresses(Cc),
                Bcc: SplitAddresses(Bcc),
                Subject: Subject,
                TextBody: Body);

            DraftOperationResult result = _editingDraftUid is uint existingUid
                ? await _composeService.UpdateDraftAsync(existingUid, request, accountId)
                : await _composeService.CreateDraftAsync(request, accountId);

            _editingDraftUid = result.DraftUid;
            _serverAttachmentsCount = 0;
            HasServerAttachmentsWarning = false;
            ServerAttachmentsWarningMessage = string.Empty;
            CanDelete = _editingDraftUid is not null;
            RefreshLocalizedLabels();

            return new DraftActionOutcome(
                Succeeded: true,
                Severity: InfoBarSeverity.Success,
                Title: AppLocalization.Get("Mailbox_DraftSavedTitle"),
                Message: result.Message,
                ShouldRefreshList: isDraftsFolderSelected);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or MailPermissionException)
        {
            return new DraftActionOutcome(
                Succeeded: false,
                Severity: InfoBarSeverity.Error,
                Title: AppLocalization.Get("Mailbox_DraftSaveErrTitle"),
                Message: ex.Message,
                ShouldRefreshList: false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new DraftActionOutcome(
                Succeeded: false,
                Severity: InfoBarSeverity.Error,
                Title: AppLocalization.Get("Mailbox_DraftSaveErrTitle"),
                Message: HumanErrorMapper.Map(ex),
                ShouldRefreshList: false);
        }
    }

    public async Task<DraftActionOutcome> SendNowAsync(string accountId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        string[] recipients = SplitAddresses(To);
        if (recipients.Length == 0)
        {
            return new DraftActionOutcome(
                Succeeded: false,
                Severity: InfoBarSeverity.Warning,
                Title: AppLocalization.Get("Mailbox_DraftNoRecipientTitle"),
                Message: AppLocalization.Get("Mailbox_DraftNoRecipientMsg"),
                ShouldRefreshList: false);
        }

        try
        {
            SendEmailRequest sendReq = new(
                To: recipients,
                Cc: SplitAddresses(Cc),
                Bcc: SplitAddresses(Bcc),
                Subject: Subject,
                TextBody: Body,
                UserConfirmed: true);

            SendOperationResult sendResult = await _composeService.SendEmailAsync(sendReq, accountId);

            // Limpieza best-effort aislada tras confirmar el envío SMTP (evita falsos errores y riesgo de doble envío)
            if (sendResult.Succeeded && !sendResult.SavedAsDraftOnly && _editingDraftUid is uint oldDraftUid)
            {
                try
                {
                    _ = await _composeService.DeleteDraftAsync(oldDraftUid, userConfirmed: true, accountId);
                }
                catch (Exception ex) when (ex is InvalidOperationException or MailPermissionException)
                {
                    System.Diagnostics.Debug.WriteLine(ex.Message);
                }
            }

            Clear();
            return new DraftActionOutcome(
                Succeeded: true,
                Severity: sendResult.SavedAsDraftOnly ? InfoBarSeverity.Informational : InfoBarSeverity.Success,
                Title: AppLocalization.Get(sendResult.SavedAsDraftOnly ? "Mailbox_DraftSavedOnlyTitle" : "Mailbox_DraftSentTitle"),
                Message: sendResult.Message,
                ShouldRefreshList: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or MailPermissionException)
        {
            return new DraftActionOutcome(
                Succeeded: false,
                Severity: InfoBarSeverity.Error,
                Title: AppLocalization.Get("Mailbox_DraftSendErrTitle"),
                Message: ex.Message,
                ShouldRefreshList: false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new DraftActionOutcome(
                Succeeded: false,
                Severity: InfoBarSeverity.Error,
                Title: AppLocalization.Get("Mailbox_DraftSendErrTitle"),
                Message: HumanErrorMapper.Map(ex),
                ShouldRefreshList: false);
        }
    }

    public async Task<DraftActionOutcome> DeleteAsync(string accountId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        if (_editingDraftUid is not uint draftUid)
        {
            return new DraftActionOutcome(
                Succeeded: false,
                Severity: InfoBarSeverity.Informational,
                Title: AppLocalization.Get("Mailbox_DeleteDraft"),
                Message: AppLocalization.Get("Mailbox_EmptyDetailDesc"),
                ShouldRefreshList: false);
        }

        try
        {
            OperationSummaryResult result = await _composeService.DeleteDraftAsync(draftUid, userConfirmed: true, accountId);
            Clear();
            return new DraftActionOutcome(
                Succeeded: true,
                Severity: InfoBarSeverity.Informational,
                Title: AppLocalization.Get("Mailbox_DraftDeletedTitle"),
                Message: result.Message,
                ShouldRefreshList: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or MailPermissionException)
        {
            return new DraftActionOutcome(
                Succeeded: false,
                Severity: InfoBarSeverity.Error,
                Title: AppLocalization.Get("Mailbox_DraftDeleteErrTitle"),
                Message: ex.Message,
                ShouldRefreshList: false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new DraftActionOutcome(
                Succeeded: false,
                Severity: InfoBarSeverity.Error,
                Title: AppLocalization.Get("Mailbox_DraftDeleteErrTitle"),
                Message: HumanErrorMapper.Map(ex),
                ShouldRefreshList: false);
        }
    }

    private void RefreshLocalizedLabels()
    {
        EditorTitle = _editingDraftUid is uint uid
            ? AppLocalization.Format("Mailbox_DraftReviewTitle", uid)
            : (IsActive ? AppLocalization.Get("Mailbox_DraftNewTitle") : AppLocalization.Get("Mailbox_NewDraft"));

        if (_serverAttachmentsCount > 0)
        {
            ServerAttachmentsWarningMessage = AppLocalization.Format("Mailbox_DraftServerAttachmentsWarn", _serverAttachmentsCount);
        }
    }

    private static string[] SplitAddresses(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        return raw
            .Split(AddressSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToArray();
    }
}
