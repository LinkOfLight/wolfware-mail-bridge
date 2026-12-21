using System.ComponentModel;
using System.Globalization;
using ModelContextProtocol.Server;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Mail;

namespace WolfWare.MailBridge.McpServer.Tools;

[McpServerToolType]
public sealed class ReadMailTools
{
    private readonly IMailReadService _readService;

    public ReadMailTools(IMailReadService readService)
    {
        _readService = readService ?? throw new ArgumentNullException(nameof(readService));
    }

    [McpServerTool(Name = "list_folders", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lista todas las carpetas del buzón resolviendo SPECIAL-USE (Recibidos, Enviados, Borradores, Papelera, Spam, Archivo y subcarpetas personalizadas) con su recuento de correos.")]
    public Task<string> ListFoldersAsync(
        [Description("Cuenta opcional (ID, correo o nombre visible). Si se omite, usa la cuenta predeterminada.")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            IReadOnlyList<FolderInfo> folders = await _readService.ListFoldersAsync(account, cancellationToken).ConfigureAwait(false);
            FolderInfo[] safeFolders = folders.Select(f => f with
            {
                FullName = MimeMessageBuilder.SanitizeHeaderValue(f.FullName),
                Name = MimeMessageBuilder.SanitizeHeaderValue(f.Name),
            }).ToArray();

            return McpJson.Serialize(new
            {
                ok = true,
                untrustedDataNotice = AppLocalization.Get("Mcp_UntrustedDataNotice"),
                count = safeFolders.Length,
                folders = safeFolders,
            });
        });

    [McpServerTool(Name = "search_emails", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Busca correos en una carpeta filtrando por remitente, destinatario, asunto, texto, rango de fechas ISO-8601, no leídos, destacados, adjuntos y paginación.")]
    public Task<string> SearchEmailsAsync(
        [Description("Carpeta o alias (por ejemplo INBOX, Enviados, Borradores, Papelera, Spam). Por defecto INBOX.")] string? folder = "INBOX",
        [Description("Texto a buscar en el remitente (From).")] string? from = null,
        [Description("Texto a buscar en el destinatario (To).")] string? to = null,
        [Description("Texto a buscar en el asunto.")] string? subject = null,
        [Description("Texto a buscar en el cuerpo del correo.")] string? text = null,
        [Description("Fecha mínima en formato ISO-8601 (ej. 2026-12-01).")] string? since = null,
        [Description("Fecha máxima en formato ISO-8601 (ej. 2026-12-31).")] string? before = null,
        [Description("true para solo sin leer, false para solo leídos.")] bool? isUnread = null,
        [Description("true para solo destacados, false para no destacados.")] bool? isFlagged = null,
        [Description("true para solo correos con adjuntos, false para sin adjuntos.")] bool? hasAttachments = null,
        [Description("Número de página (empezando en 1).")] int page = 1,
        [Description("Resultados por página (entre 1 y 100, por defecto 25).")] int pageSize = 25,
        [Description("Cuenta opcional (ID, correo o nombre visible). Si se omite, usa la cuenta predeterminada.")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            EmailSearchQuery query = new(
                Folder: string.IsNullOrWhiteSpace(folder) ? "INBOX" : folder,
                From: from,
                To: to,
                Subject: subject,
                Text: text,
                Since: ParseOptionalDate(since),
                Before: ParseOptionalDate(before),
                IsUnread: isUnread,
                IsFlagged: isFlagged,
                HasAttachments: hasAttachments,
                Page: page,
                PageSize: pageSize);

            EmailSearchResult result = await _readService.SearchEmailsAsync(query, account, cancellationToken).ConfigureAwait(false);
            EmailSearchResult guarded = result with
            {
                Folder = MimeMessageBuilder.SanitizeHeaderValue(result.Folder),
                Items = result.Items.Select(SanitizeSummary).ToArray(),
            };

            return McpJson.Serialize(new
            {
                ok = true,
                untrustedDataNotice = AppLocalization.Get("Mcp_UntrustedDataNotice"),
                result = guarded,
            });
        });

    [McpServerTool(Name = "get_email", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Obtiene el detalle completo de un correo por carpeta y UID, incluyendo texto limpio, metadatos de hilo (Message-ID/In-Reply-To/References), adjuntos y delimitación anti-prompt injection.")]
    public Task<string> GetEmailAsync(
        [Description("UID numérico del correo.")] uint uid,
        [Description("Carpeta donde se encuentra el correo (por defecto INBOX).")] string folder = "INBOX",
        [Description("Cuenta opcional (ID, correo o nombre visible). Si se omite, usa la cuenta predeterminada.")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            EmailDetailDto detail = await _readService.GetEmailAsync(folder, uid, account, cancellationToken).ConfigureAwait(false);
            return McpJson.Serialize(new
            {
                ok = true,
                untrustedDataNotice = AppLocalization.Get("Mcp_UntrustedDataNotice"),
                email = WrapDetail(detail),
            });
        });

    [McpServerTool(Name = "get_thread", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Recupera la conversación completa (hilo) asociada a un correo usando Message-ID, In-Reply-To y References con delimitación anti-prompt injection.")]
    public Task<string> GetThreadAsync(
        [Description("UID numérico de un correo perteneciente al hilo.")] uint uid,
        [Description("Carpeta donde buscar el hilo (por defecto INBOX).")] string folder = "INBOX",
        [Description("Cuenta opcional (ID, correo o nombre visible). Si se omite, usa la cuenta predeterminada.")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            EmailThreadDto thread = await _readService.GetThreadAsync(folder, uid, account, cancellationToken).ConfigureAwait(false);
            EmailThreadDto guarded = thread with
            {
                RootSubject = MimeMessageBuilder.SanitizeHeaderValue(thread.RootSubject),
                Messages = thread.Messages.Select(WrapDetail).ToArray(),
            };

            return McpJson.Serialize(new
            {
                ok = true,
                untrustedDataNotice = AppLocalization.Get("Mcp_UntrustedDataNotice"),
                thread = guarded,
            });
        });

    [McpServerTool(Name = "list_attachments", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lista los archivos adjuntos de un correo indicando identificador, nombre, tipo MIME y tamaño.")]
    public Task<string> ListAttachmentsAsync(
        [Description("UID numérico del correo.")] uint uid,
        [Description("Carpeta donde se encuentra el correo (por defecto INBOX).")] string folder = "INBOX",
        [Description("Cuenta opcional (ID, correo o nombre visible). Si se omite, usa la cuenta predeterminada.")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            IReadOnlyList<AttachmentInfoDto> attachments = await _readService
                .ListAttachmentsAsync(folder, uid, account, cancellationToken)
                .ConfigureAwait(false);

            AttachmentInfoDto[] safeAttachments = attachments
                .Select(a => a with
                {
                    FileName = MimeMessageBuilder.SanitizeHeaderValue(a.FileName),
                    ContentType = MimeMessageBuilder.SanitizeHeaderValue(a.ContentType),
                })
                .ToArray();

            return McpJson.Serialize(new
            {
                ok = true,
                untrustedDataNotice = AppLocalization.Get("Mcp_UntrustedDataNotice"),
                count = safeAttachments.Length,
                attachments = safeAttachments,
            });
        });

    [McpServerTool(Name = "download_attachment", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Descarga un archivo adjunto de un correo a la carpeta segura de descargas de WolfWare Mail Bridge (con subcarpeta relativa opcional, protección anti-path traversal y límite de tamaño).")]
    public Task<string> DownloadAttachmentAsync(
        [Description("UID numérico del correo.")] uint uid,
        [Description("Nombre exacto del adjunto o número PartId devuelto por list_attachments.")] string attachment,
        [Description("Carpeta donde se encuentra el correo (por defecto INBOX).")] string folder = "INBOX",
        [Description("Subcarpeta relativa opcional dentro de la carpeta segura de descargas de WolfWare Mail Bridge.")] string? subFolder = null,
        [Description("Cuenta opcional (ID, correo o nombre visible). Si se omite, usa la cuenta predeterminada.")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            DownloadedAttachmentDto downloaded = await _readService
                .DownloadAttachmentAsync(folder, uid, attachment, subFolder, account, cancellationToken)
                .ConfigureAwait(false);

            return McpJson.Serialize(new { ok = true, downloaded });
        });

    private static EmailSummaryDto SanitizeSummary(EmailSummaryDto item) =>
        item with
        {
            Folder = MimeMessageBuilder.SanitizeHeaderValue(item.Folder),
            MessageId = item.MessageId is null ? null : MimeMessageBuilder.SanitizeHeaderValue(item.MessageId),
            Subject = MimeMessageBuilder.SanitizeHeaderValue(item.Subject),
            From = MimeMessageBuilder.SanitizeHeaderValue(item.From),
            To = item.To.Select(MimeMessageBuilder.SanitizeHeaderValue).ToArray(),
        };

    private static EmailDetailDto WrapDetail(EmailDetailDto detail) =>
        detail with
        {
            Folder = MimeMessageBuilder.SanitizeHeaderValue(detail.Folder),
            MessageId = detail.MessageId is null ? null : MimeMessageBuilder.SanitizeHeaderValue(detail.MessageId),
            InReplyTo = detail.InReplyTo is null ? null : MimeMessageBuilder.SanitizeHeaderValue(detail.InReplyTo),
            References = detail.References.Select(MimeMessageBuilder.SanitizeHeaderValue).ToArray(),
            Subject = MimeMessageBuilder.SanitizeHeaderValue(detail.Subject),
            From = MimeMessageBuilder.SanitizeHeaderValue(detail.From),
            To = detail.To.Select(MimeMessageBuilder.SanitizeHeaderValue).ToArray(),
            Cc = detail.Cc.Select(MimeMessageBuilder.SanitizeHeaderValue).ToArray(),
            Bcc = detail.Bcc?.Select(MimeMessageBuilder.SanitizeHeaderValue).ToArray(),
            PlainTextBody = MimeMessageBuilder.WrapUntrustedEmailContent(detail.PlainTextBody),
            Attachments = detail.Attachments
                .Select(a => a with
                {
                    FileName = MimeMessageBuilder.SanitizeHeaderValue(a.FileName),
                    ContentType = MimeMessageBuilder.SanitizeHeaderValue(a.ContentType),
                })
                .ToArray(),
        };

    private static DateTimeOffset? ParseOptionalDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (DateTimeOffset.TryParse(raw.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset parsed))
        {
            return parsed;
        }

        throw new ArgumentException(AppLocalization.Format("Mail_InvalidDateArg", raw));
    }
}
