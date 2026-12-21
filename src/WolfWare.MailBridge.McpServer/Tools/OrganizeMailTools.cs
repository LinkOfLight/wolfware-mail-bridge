using System.ComponentModel;
using ModelContextProtocol.Server;
using WolfWare.MailBridge.Core.Mail;

namespace WolfWare.MailBridge.McpServer.Tools;

[McpServerToolType]
public sealed class OrganizeMailTools
{
    private readonly IMailOrganizeService _organizeService;

    public OrganizeMailTools(IMailOrganizeService organizeService)
    {
        _organizeService = organizeService ?? throw new ArgumentNullException(nameof(organizeService));
    }

    [McpServerTool(Name = "mark_emails", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Marca uno o varios correos como leídos/no leídos y/o destacados/sin destacar.")]
    public Task<string> MarkEmailsAsync(
        [Description("Lista de UIDs numéricos de correos a actualizar.")] uint[] uids,
        [Description("Carpeta que contiene los correos (por defecto INBOX).")] string folder = "INBOX",
        [Description("true para marcar como leído, false para marcar como no leído.")] bool? isRead = null,
        [Description("true para destacar, false para quitar destacado.")] bool? isFlagged = null,
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            OperationSummaryResult result = await _organizeService
                .MarkEmailsAsync(folder, uids, isRead, isFlagged, account, cancellationToken)
                .ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, result });
        });

    [McpServerTool(Name = "move_emails", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Mueve uno o varios correos de una carpeta origen a una carpeta destino.")]
    public Task<string> MoveEmailsAsync(
        [Description("Carpeta origen (ej. INBOX).")] string sourceFolder,
        [Description("Carpeta destino (ej. Archivo, Proyectos/Clientes).")] string destinationFolder,
        [Description("Lista de UIDs numéricos de correos a mover.")] uint[] uids,
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            OperationSummaryResult result = await _organizeService
                .MoveEmailsAsync(sourceFolder, destinationFolder, uids, account, cancellationToken)
                .ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, result });
        });

    [McpServerTool(Name = "copy_emails", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Copia uno o varios correos de una carpeta origen a una carpeta destino sin eliminarlos del origen.")]
    public Task<string> CopyEmailsAsync(
        [Description("Carpeta origen (ej. INBOX).")] string sourceFolder,
        [Description("Carpeta destino.")] string destinationFolder,
        [Description("Lista de UIDs numéricos de correos a copiar.")] uint[] uids,
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            OperationSummaryResult result = await _organizeService
                .CopyEmailsAsync(sourceFolder, destinationFolder, uids, account, cancellationToken)
                .ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, result });
        });

    [McpServerTool(Name = "create_folder", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Crea una carpeta o subcarpeta nueva en el buzón IMAP y la suscribe.")]
    public Task<string> CreateFolderAsync(
        [Description("Nombre de la nueva carpeta.")] string folderName,
        [Description("Carpeta padre opcional si se crea una subcarpeta.")] string? parentFolder = null,
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            OperationSummaryResult result = await _organizeService
                .CreateFolderAsync(folderName, parentFolder, account, cancellationToken)
                .ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, result });
        });

    [McpServerTool(Name = "rename_folder", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Renombra una carpeta personalizada existente del buzón (protege carpetas del sistema).")]
    public Task<string> RenameFolderAsync(
        [Description("Nombre actual de la carpeta.")] string currentFolder,
        [Description("Nuevo nombre para la carpeta.")] string newName,
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            OperationSummaryResult result = await _organizeService
                .RenameFolderAsync(currentFolder, newName, account, cancellationToken)
                .ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, result });
        });

    [McpServerTool(Name = "delete_folder", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Elimina permanentemente una carpeta personalizada del buzón (protege carpetas del sistema; requiere Modo Autónomo Total en cuentas supervisadas).")]
    public Task<string> DeleteFolderAsync(
        [Description("Nombre completo de la carpeta personalizada a eliminar.")] string folderName,
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            OperationSummaryResult result = await _organizeService
                .DeleteFolderAsync(folderName, userConfirmed: false, account, cancellationToken)
                .ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, result });
        });

    [McpServerTool(Name = "trash_emails", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Mueve uno o varios correos a la carpeta Papelera del buzón (recuperables desde Webmail u Outlook).")]
    public Task<string> TrashEmailsAsync(
        [Description("Lista de UIDs numéricos de correos a enviar a la papelera.")] uint[] uids,
        [Description("Carpeta origen (por defecto INBOX).")] string sourceFolder = "INBOX",
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            OperationSummaryResult result = await _organizeService
                .TrashEmailsAsync(sourceFolder, uids, account, cancellationToken)
                .ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, result });
        });

    [McpServerTool(Name = "delete_emails_permanently", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Elimina permanentemente (EXPUNGE) uno o varios correos de forma irreversible (requiere Modo Autónomo Total; en modo supervisado usa trash_emails).")]
    public Task<string> DeleteEmailsPermanentlyAsync(
        [Description("Lista de UIDs numéricos de correos a eliminar permanentemente.")] uint[] uids,
        [Description("Carpeta que contiene los correos (por ejemplo Papelera o INBOX).")] string folder = "Trash",
        [Description("Cuenta opcional (ID, correo o nombre visible).")] string? account = null,
        CancellationToken cancellationToken = default) =>
        McpJson.ExecuteSafeAsync(async () =>
        {
            OperationSummaryResult result = await _organizeService
                .DeleteEmailsPermanentlyAsync(folder, uids, userConfirmed: false, account, cancellationToken)
                .ConfigureAwait(false);
            return McpJson.Serialize(new { ok = result.Succeeded, result });
        });
}
