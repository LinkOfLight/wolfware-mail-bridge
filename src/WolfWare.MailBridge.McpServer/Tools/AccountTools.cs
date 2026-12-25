using System.ComponentModel;
using ModelContextProtocol.Server;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Mail;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.McpServer.Tools;

[McpServerToolType]
public sealed class AccountTools
{
    private readonly AccountStore _accountStore;
    private readonly IMailReadService _readService;
    private readonly AppPreferencesStore? _preferencesStore;

    public AccountTools(
        AccountStore accountStore,
        IMailReadService readService,
        AppPreferencesStore? preferencesStore = null)
    {
        _accountStore = accountStore ?? throw new ArgumentNullException(nameof(accountStore));
        _readService = readService ?? throw new ArgumentNullException(nameof(readService));
        _preferencesStore = preferencesStore;
    }

    [McpServerTool(Name = "list_accounts", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lista todas las cuentas de correo configuradas en WolfWare Mail Bridge (sin exponer contraseñas), indicando cuenta predeterminada, estado y permisos.")]
    public Task<string> ListAccountsAsync(CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            if (_preferencesStore?.LoadStrict().IsAiAccessPaused == true)
            {
                throw new MailPermissionException(
                    new PermissionDecision(PermissionOutcome.Denied, AppLocalization.Get("Perm_AiAccessGloballyPaused")));
            }

            IReadOnlyList<MailAccount> accounts = await _accountStore.GetAllAsync(cancellationToken).ConfigureAwait(false);
            McpCallerScope? callerScope = McpCallerScopeAmbient.Current;
            if (callerScope?.AllowedAccountIds is not null)
            {
                accounts = accounts.Where(a => callerScope.IsAccountAllowed(a.Id)).ToArray();
            }

            var payload = accounts.Select(a => new
            {
                a.Id,
                a.DisplayName,
                a.EmailAddress,
                a.Domain,
                a.IsDefault,
                a.IsEnabled,
                permissionLevel = a.EffectivePermissions.Level,
                requireConfirmationBeforeSendOrDelete = a.EffectivePermissions.RequireConfirmationBeforeSendOrDelete,
                requireConfirmationForAttachments = a.EffectivePermissions.RequireConfirmationForAttachments,
                blockSpamFolder = a.EffectivePermissions.BlockSpamFolder,
                maxAutonomousSendsPerHour = a.EffectivePermissions.EffectiveMaxAutonomousSendsPerHour,
                autonomousMode = a.EffectivePermissions.IsFullAutonomousMode,
                executionModeGuidance = AppLocalization.Get(
                    a.EffectivePermissions.IsFullAutonomousMode ? "Mcp_GuidanceAutonomous" : "Mcp_GuidanceSupervised"),
                a.WebmailUrl,
                a.LastCheckedAtUtc,
                a.LastKnownTotalMessages,
                a.LastKnownUnreadMessages,
            });

            return McpJson.Serialize(new { ok = true, count = accounts.Count, accounts = payload });
        });

    [McpServerTool(Name = "get_mailbox_stats", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Consulta en vivo vía IMAP STATUS el recuento real y contrastable de correos del buzón (total y desglose por Recibidos, Sin leer, Borradores, Enviados, Papelera, Spam y carpetas personalizadas).")]
    public Task<string> GetMailboxStatsAsync(
        [Description("Cuenta opcional (ID, correo o nombre visible). Si se omite, usa la cuenta predeterminada.")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            MailboxStats stats = await _readService.GetMailboxStatsAsync(account, cancellationToken).ConfigureAwait(false);
            MailboxStats sanitized = stats with
            {
                Folders = stats.Folders.Select(f => f with
                {
                    FullName = MimeMessageBuilder.SanitizeHeaderValue(f.FullName),
                    Name = MimeMessageBuilder.SanitizeHeaderValue(f.Name),
                }).ToArray(),
            };

            return McpJson.Serialize(new
            {
                ok = true,
                untrustedDataNotice = AppLocalization.Get("Mcp_UntrustedDataNotice"),
                stats = sanitized,
            });
        });
}
