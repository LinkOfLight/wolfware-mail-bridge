using System.ComponentModel;
using ModelContextProtocol.Server;
using WolfWare.MailBridge.Core.Mail;

namespace WolfWare.MailBridge.McpServer.Tools;

[McpServerToolType]
public sealed class ComposeMailTools
{
    private readonly IMailComposeService _composeService;

    public ComposeMailTools(IMailComposeService composeService)
    {
        _composeService = composeService ?? throw new ArgumentNullException(nameof(composeService));
    }

    [McpServerTool(Name = "create_draft", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Crea un borrador real vía IMAP APPEND en la carpeta Borradores (visible al instante en Webmail, Outlook y Thunderbird).")]
    public Task<string> CreateDraftAsync(
        [Description("Asunto del borrador.")] string subject,
        [Description("Cuerpo en texto plano.")] string textBody,
        [Description("Destinatarios principales (To).")] string[]? to = null,
        [Description("Destinatarios en copia (Cc).")] string[]? cc = null,
        [Description("Destinatarios en copia oculta (Bcc).")] string[]? bcc = null,
        [Description("Cuerpo HTML opcional (sanitizado por lista blanca).")] string? htmlBody = null,
        [Description("Rutas locales de archivos adjuntos opcionales (se bloquean carpetas de credenciales y sistema).")] string[]? attachmentPaths = null,
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            DraftRequest request = new(to, cc, bcc, subject, textBody, htmlBody, attachmentPaths);
            DraftOperationResult result = await _composeService.CreateDraftAsync(request, account, cancellationToken).ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, draft = result });
        });

    [McpServerTool(Name = "update_draft", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Reemplaza un borrador existente por UID creando la versión actualizada en Borradores y retirando la anterior (verifica flag \\Draft).")]
    public Task<string> UpdateDraftAsync(
        [Description("UID del borrador existente a actualizar.")] uint draftUid,
        [Description("Asunto actualizado.")] string subject,
        [Description("Cuerpo en texto plano actualizado.")] string textBody,
        [Description("Destinatarios principales (To).")] string[]? to = null,
        [Description("Destinatarios en copia (Cc).")] string[]? cc = null,
        [Description("Destinatarios en copia oculta (Bcc).")] string[]? bcc = null,
        [Description("Cuerpo HTML opcional (sanitizado por lista blanca).")] string? htmlBody = null,
        [Description("Rutas locales de archivos adjuntos opcionales.")] string[]? attachmentPaths = null,
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            DraftRequest request = new(to, cc, bcc, subject, textBody, htmlBody, attachmentPaths);
            DraftOperationResult result = await _composeService.UpdateDraftAsync(draftUid, request, account, cancellationToken).ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, draft = result });
        });

    [McpServerTool(Name = "delete_draft", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Elimina un borrador por UID de la carpeta Borradores (requiere Modo Autónomo Total; en modo supervisado se gestiona desde la aplicación).")]
    public Task<string> DeleteDraftAsync(
        [Description("UID del borrador a eliminar.")] uint draftUid,
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            // En MCP nunca se confía en un booleano auto-confirmado por el LLM; en cuentas supervisadas bloquea, en Modo Autónomo Total ejecuta directamente.
            OperationSummaryResult result = await _composeService.DeleteDraftAsync(draftUid, userConfirmed: false, account, cancellationToken).ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, result });
        });

    [McpServerTool(Name = "send_email", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("Envía un correo electrónico por SMTP con copia automática en Enviados si la cuenta tiene Modo Autónomo Total; en cuentas supervisadas guarda automáticamente un borrador seguro para revisión humana.")]
    public Task<string> SendEmailAsync(
        [Description("Destinatarios principales (To).")] string[] to,
        [Description("Asunto del correo.")] string subject,
        [Description("Cuerpo en texto plano.")] string textBody,
        [Description("Destinatarios en copia (Cc).")] string[]? cc = null,
        [Description("Destinatarios en copia oculta (Bcc).")] string[]? bcc = null,
        [Description("Cuerpo HTML opcional (sanitizado por lista blanca).")] string? htmlBody = null,
        [Description("Rutas locales de archivos adjuntos opcionales.")] string[]? attachmentPaths = null,
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            SendEmailRequest request = new(to, cc, bcc, subject, textBody, htmlBody, attachmentPaths, UserConfirmed: false);
            SendOperationResult result = await _composeService.SendEmailAsync(request, account, cancellationToken).ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, result });
        });

    [McpServerTool(Name = "reply_email", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("Responde a un correo manteniendo cabeceras de hilo (In-Reply-To/References). Envía directamente en Modo Autónomo Total o guarda borrador en modo supervisado.")]
    public Task<string> ReplyEmailAsync(
        [Description("UID numérico del correo al que responder.")] uint uid,
        [Description("Texto de la respuesta.")] string textBody,
        [Description("Carpeta donde está el correo original (por defecto INBOX).")] string folder = "INBOX",
        [Description("Cuerpo HTML opcional (sanitizado por lista blanca).")] string? htmlBody = null,
        [Description("true para Responder a todos, false para responder solo al remitente.")] bool replyAll = false,
        [Description("Rutas locales de archivos adjuntos opcionales.")] string[]? attachmentPaths = null,
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            SendOperationResult result = await _composeService
                .ReplyEmailAsync(folder, uid, textBody, htmlBody, replyAll, attachmentPaths, userConfirmed: false, account, cancellationToken)
                .ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, result });
        });

    [McpServerTool(Name = "forward_email", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("Reenvía un correo existente a nuevos destinatarios. Envía directamente en Modo Autónomo Total o guarda borrador en modo supervisado.")]
    public Task<string> ForwardEmailAsync(
        [Description("UID numérico del correo a reenviar.")] uint uid,
        [Description("Destinatarios principales (To).")] string[] to,
        [Description("Carpeta donde está el correo original (por defecto INBOX).")] string folder = "INBOX",
        [Description("Destinatarios en copia (Cc).")] string[]? cc = null,
        [Description("Destinatarios en copia oculta (Bcc).")] string[]? bcc = null,
        [Description("Nota introductoria opcional antes del correo reenviado.")] string? note = null,
        [Description("Rutas locales de archivos adjuntos opcionales.")] string[]? attachmentPaths = null,
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            SendOperationResult result = await _composeService
                .ForwardEmailAsync(folder, uid, to, cc, bcc, note, attachmentPaths, userConfirmed: false, account, cancellationToken)
                .ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, result });
        });
}
