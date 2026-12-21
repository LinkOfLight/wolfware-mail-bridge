using MailKit;

namespace WolfWare.MailBridge.Core.Mail;

public static class SpecialFolderResolver
{
    private static readonly HashSet<string> InboxNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "INBOX", "Recibidos", "Bandeja de entrada", "Entrada",
    };

    private static readonly HashSet<string> SentNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Sent", "Sent Items", "Sent Messages", "Sent Mail", "Enviados", "Elementos enviados", "Mensajes enviados",
    };

    private static readonly HashSet<string> DraftsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Drafts", "Draft", "Borradores", "Borrador",
    };

    private static readonly HashSet<string> TrashNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Trash", "Deleted", "Deleted Items", "Deleted Messages", "Bin", "Papelera", "Elementos eliminados",
    };

    private static readonly HashSet<string> JunkNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Junk", "Junk E-mail", "Junk Email", "Spam", "Bulk Mail", "Correo no deseado", "Correo basura",
    };

    private static readonly HashSet<string> ArchiveNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Archive", "Archives", "All Mail", "Archivo", "Archivados", "Todos",
    };

    public static FolderRole Classify(FolderAttributes attributes, string fullName, string? displayName = null)
    {
        if (attributes.HasFlag(FolderAttributes.Inbox))
        {
            return FolderRole.Inbox;
        }

        if (attributes.HasFlag(FolderAttributes.Sent))
        {
            return FolderRole.Sent;
        }

        if (attributes.HasFlag(FolderAttributes.Drafts))
        {
            return FolderRole.Drafts;
        }

        if (attributes.HasFlag(FolderAttributes.Trash))
        {
            return FolderRole.Trash;
        }

        if (attributes.HasFlag(FolderAttributes.Junk))
        {
            return FolderRole.Junk;
        }

        if (attributes.HasFlag(FolderAttributes.Archive))
        {
            return FolderRole.Archive;
        }

        string leaf = ExtractLeafName(string.IsNullOrWhiteSpace(displayName) ? fullName : displayName);
        string fullTrimmed = fullName.Trim();

        if (InboxNames.Contains(fullTrimmed) || InboxNames.Contains(leaf))
        {
            return FolderRole.Inbox;
        }

        if (SentNames.Contains(leaf))
        {
            return FolderRole.Sent;
        }

        if (DraftsNames.Contains(leaf))
        {
            return FolderRole.Drafts;
        }

        if (TrashNames.Contains(leaf))
        {
            return FolderRole.Trash;
        }

        if (JunkNames.Contains(leaf))
        {
            return FolderRole.Junk;
        }

        if (ArchiveNames.Contains(leaf))
        {
            return FolderRole.Archive;
        }

        return FolderRole.Custom;
    }

    public static FolderRole? TryParseRequestedRole(string? folderSelector)
    {
        if (string.IsNullOrWhiteSpace(folderSelector))
        {
            return FolderRole.Inbox;
        }

        string normalized = folderSelector.Trim();
        if (InboxNames.Contains(normalized))
        {
            return FolderRole.Inbox;
        }

        if (SentNames.Contains(normalized))
        {
            return FolderRole.Sent;
        }

        if (DraftsNames.Contains(normalized))
        {
            return FolderRole.Drafts;
        }

        if (TrashNames.Contains(normalized))
        {
            return FolderRole.Trash;
        }

        if (JunkNames.Contains(normalized))
        {
            return FolderRole.Junk;
        }

        if (ArchiveNames.Contains(normalized))
        {
            return FolderRole.Archive;
        }

        return null;
    }

    private static string ExtractLeafName(string name)
    {
        string trimmed = name.Trim();
        int slash = trimmed.LastIndexOf('/');
        int dot = trimmed.LastIndexOf('.');
        int idx = Math.Max(slash, dot);
        return idx >= 0 && idx < trimmed.Length - 1 ? trimmed[(idx + 1)..].Trim() : trimmed;
    }
}
