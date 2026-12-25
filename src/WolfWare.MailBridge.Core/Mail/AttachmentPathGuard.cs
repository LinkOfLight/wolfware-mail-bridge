using System.Globalization;
using System.Text;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.Mail;

public static class AttachmentPathGuard
{
    public const long DefaultMaxAttachmentBytes = 25 * 1024 * 1024;
    private const int MaxFileNameLength = 150;

    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static readonly HashSet<string> BlockedCredentialExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".dpapi", ".pfx", ".p12", ".pem", ".key", ".kdbx", ".kdb", ".jks", ".ppk", ".ovpn", ".rdp",
    };

    private static readonly HashSet<string> BlockedSensitiveFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".env", ".claude.json", ".npmrc", ".netrc", ".git-credentials", ".pypirc",
        ".gitconfig", ".pgpass", ".my.cnf", "ntuser.dat",
        "id_rsa", "id_ed25519", "id_ecdsa", "id_dsa", "credentials.json",
    };

    private static readonly string[] BlockedUserSensitiveSegments =
    [
        ".ssh", ".gnupg", ".aws", ".azure", ".kube", ".docker",
        ".codex", ".claude", ".claude.json", ".gemini", ".cursor", ".codeium",
        ".npmrc", ".netrc", ".git-credentials", ".pypirc", ".gitconfig", ".pgpass", ".my.cnf", ".env",
    ];

    private static readonly char[] PathSeparators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    private static readonly HashSet<char> InvalidFileChars =
        [.. Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|'])];

    public static string SanitizeFileName(string? rawFileName)
    {
        if (string.IsNullOrWhiteSpace(rawFileName))
        {
            return "adjunto.bin";
        }

        string leaf = rawFileName.Replace('\\', '/');
        int lastSlash = leaf.LastIndexOf('/');
        if (lastSlash >= 0)
        {
            leaf = leaf[(lastSlash + 1)..];
        }

        StringBuilder sb = new(leaf.Length);
        foreach (char ch in leaf)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.Format)
            {
                continue;
            }

            sb.Append(char.IsControl(ch) || InvalidFileChars.Contains(ch) ? '_' : ch);
        }

        string cleaned = sb.ToString().Trim().Trim('.');
        while (cleaned.Contains("..", StringComparison.Ordinal))
        {
            cleaned = cleaned.Replace("..", "_", StringComparison.Ordinal);
        }

        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return "adjunto.bin";
        }

        string ext = Path.GetExtension(cleaned);
        string stem = Path.GetFileNameWithoutExtension(cleaned).TrimEnd('.', ' ');
        if (string.IsNullOrWhiteSpace(stem))
        {
            stem = "adjunto";
        }

        string baseSegment = stem.Split('.')[0];
        if (ReservedWindowsNames.Contains(stem) || ReservedWindowsNames.Contains(baseSegment))
        {
            stem = $"_{stem}";
        }

        if (ext.Length > 20)
        {
            ext = ext[..20];
        }

        int maxStemLen = Math.Max(1, MaxFileNameLength - ext.Length);
        if (stem.Length > maxStemLen)
        {
            stem = stem[..maxStemLen];
        }

        return $"{stem}{ext}";
    }

    public static string ResolveSafeSubdirectory(string baseDirectory, string? relativeSubFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        string fullBase = Path.GetFullPath(baseDirectory);

        if (string.IsNullOrWhiteSpace(relativeSubFolder))
        {
            return fullBase;
        }

        string trimmed = relativeSubFolder.Trim();
        if (Path.IsPathRooted(trimmed)
            || trimmed.Any(ch => char.IsControl(ch) || CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.Format)
            || trimmed.Contains(':', StringComparison.Ordinal))
        {
            throw new InvalidOperationException(AppLocalization.Get("Attach_InvalidSubFolder"));
        }

        string[] segments = trimmed.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
        foreach (string seg in segments)
        {
            string baseSeg = seg.TrimEnd('.', ' ').Split('.')[0];
            if (seg.EndsWith('.') || seg.EndsWith(' ') || ReservedWindowsNames.Contains(baseSeg))
            {
                throw new InvalidOperationException(AppLocalization.Get("Attach_InvalidSubFolder"));
            }
        }

        string candidate = Path.GetFullPath(Path.Combine(fullBase, trimmed));
        if (!string.Equals(candidate, fullBase, StringComparison.OrdinalIgnoreCase))
        {
            AssertWithinBaseDirectory(fullBase, candidate, "Attach_InvalidSubFolder");
        }

        return candidate;
    }

    public static string ResolveSafeDownloadPath(
        string baseDirectory,
        string? rawFileName,
        long declaredSizeBytes,
        long maxSizeBytes = DefaultMaxAttachmentBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);

        if (declaredSizeBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(declaredSizeBytes), AppLocalization.Get("Attach_InvalidSize"));
        }

        if (declaredSizeBytes > maxSizeBytes)
        {
            string maxMb = (maxSizeBytes / (1024.0 * 1024.0)).ToString("0.#", AppLocalization.CurrentCulture);
            throw new InvalidOperationException(AppLocalization.Format("Attach_TooLarge", maxMb));
        }

        string fullBase = Path.GetFullPath(baseDirectory);
        EnsureDirectoryWithoutSymlinks(fullBase);

        string safeName = SanitizeFileName(rawFileName);
        string stem = Path.GetFileNameWithoutExtension(safeName);
        string ext = Path.GetExtension(safeName);

        for (int attempt = 0; attempt < 1000; attempt++)
        {
            string fileName = attempt == 0 ? safeName : $"{stem} ({attempt}){ext}";
            string candidate = Path.GetFullPath(Path.Combine(fullBase, fileName));
            AssertWithinBaseDirectory(fullBase, candidate, "Attach_PathEscapeBlocked");

            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        string fallback = Path.GetFullPath(Path.Combine(fullBase, $"{stem}_{Guid.NewGuid():N}{ext}"));
        AssertWithinBaseDirectory(fullBase, fallback, "Attach_PathEscapeBlocked");
        return fallback;
    }

    public static string ValidateLocalUploadAttachmentPath(
        string rawPath,
        string? protectedRootDirectory = null,
        long maxSizeBytes = DefaultMaxAttachmentBytes,
        string? allowedUploadDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(rawPath)
            || rawPath.Any(ch => char.IsControl(ch) || CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.Format))
        {
            throw new ArgumentException(AppLocalization.Get("Attach_InvalidPath"), nameof(rawPath));
        }

        string trimmed = rawPath.Trim();
        string slashNormalized = trimmed.Replace('/', '\\');

        // Bloquear UNC (\\, \/, /\), prefijos NT (\??\, \?\, \\.\) y flujos NTFS ADS antes de tocar el disco
        if (slashNormalized.StartsWith(@"\\", StringComparison.Ordinal)
            || slashNormalized.StartsWith(@"\?", StringComparison.Ordinal)
            || HasAlternateDataStreamColon(slashNormalized))
        {
            throw new InvalidOperationException(AppLocalization.Get("Attach_BlockedSensitivePath"));
        }

        if (OperatingSystem.IsWindows() && !IsStandardWindowsDrivePath(slashNormalized))
        {
            throw new InvalidOperationException(AppLocalization.Get("Attach_BlockedSensitivePath"));
        }

        string fullPath = Path.GetFullPath(trimmed);
        if (OperatingSystem.IsWindows() && !IsStandardWindowsDrivePath(fullPath))
        {
            throw new InvalidOperationException(AppLocalization.Get("Attach_BlockedSensitivePath"));
        }

        if (HasReservedDeviceSegment(fullPath) || IsBlockedSensitivePath(fullPath, protectedRootDirectory))
        {
            throw new InvalidOperationException(AppLocalization.Get("Attach_BlockedSensitivePath"));
        }

        if (!string.IsNullOrWhiteSpace(allowedUploadDirectory))
        {
            string fullAllowedDir = Path.GetFullPath(allowedUploadDirectory.Trim());
            if (!IsPathEqualOrChild(fullPath, fullAllowedDir)
                || string.Equals(fullPath, fullAllowedDir, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(AppLocalization.Format("Attach_OutsideAllowedOutbox", fullAllowedDir));
            }
        }

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException(AppLocalization.Get("Attach_NotFound"), fullPath);
        }

        FileInfo info = new(fullPath);
        if (IsReparseOrSymlink(info))
        {
            throw new InvalidOperationException(AppLocalization.Get("Attach_SymlinkBlocked"));
        }

        ValidateAncestorChainNoSymlinks(info.Directory, "Attach_SymlinkBlocked");

        if (info.Length > maxSizeBytes)
        {
            string maxMb = (maxSizeBytes / (1024.0 * 1024.0)).ToString("0.#", AppLocalization.CurrentCulture);
            throw new InvalidOperationException(AppLocalization.Format("Attach_FileTooLarge", info.Name, maxMb));
        }

        return fullPath;
    }

    internal static void AssertPathNotSymlinkOrJunction(string targetPath, string errorMessage)
    {
        string fullPath = Path.GetFullPath(targetPath);
        if (File.Exists(fullPath) && IsReparseOrSymlink(new FileInfo(fullPath)))
        {
            throw new InvalidOperationException(errorMessage);
        }

        DirectoryInfo? cursor = Directory.Exists(fullPath) ? new DirectoryInfo(fullPath) : new FileInfo(fullPath).Directory;
        while (cursor is not null)
        {
            if (cursor.Exists && IsReparseOrSymlink(cursor))
            {
                throw new InvalidOperationException(errorMessage);
            }

            cursor = cursor.Parent;
        }
    }

    private static bool IsStandardWindowsDrivePath(string path) =>
        path.Length >= 3
        && char.IsAsciiLetter(path[0])
        && path[1] == ':'
        && path[2] == '\\'
        && !path.StartsWith(@"\\", StringComparison.Ordinal);

    private static bool IsBlockedSensitivePath(string fullPath, string? protectedRootDirectory)
    {
        string ext = Path.GetExtension(fullPath);
        if (BlockedCredentialExtensions.Contains(ext))
        {
            return true;
        }

        string fileName = Path.GetFileName(fullPath);
        if (IsBlockedSensitiveFileName(fileName))
        {
            return true;
        }

        string[] pathParts = fullPath.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
        foreach (string part in pathParts)
        {
            if (BlockedUserSensitiveSegments.Contains(part, StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        string tempRoot = Path.GetFullPath(Path.GetTempPath());
        if (IsPathEqualOrChild(fullPath, tempRoot))
        {
            return !string.IsNullOrWhiteSpace(protectedRootDirectory)
                && IsPathEqualOrChild(fullPath, Path.GetFullPath(protectedRootDirectory));
        }

        List<string> blockedRoots = [];
        if (!string.IsNullOrWhiteSpace(protectedRootDirectory))
        {
            blockedRoots.Add(Path.GetFullPath(protectedRootDirectory));
        }

        AddSpecialFolderIfSet(blockedRoots, Environment.SpecialFolder.ApplicationData);
        AddSpecialFolderIfSet(blockedRoots, Environment.SpecialFolder.LocalApplicationData);
        AddSpecialFolderIfSet(blockedRoots, Environment.SpecialFolder.CommonApplicationData);
        AddSpecialFolderIfSet(blockedRoots, Environment.SpecialFolder.Windows);

        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            foreach (string segment in BlockedUserSensitiveSegments)
            {
                blockedRoots.Add(Path.GetFullPath(Path.Combine(userProfile, segment)));
            }
        }

        return blockedRoots.Any(root => IsPathEqualOrChild(fullPath, root));
    }

    private static bool IsBlockedSensitiveFileName(string fileName) =>
        BlockedSensitiveFileNames.Contains(fileName)
        || fileName.StartsWith(".env.", StringComparison.OrdinalIgnoreCase)
        || fileName.StartsWith(".claude.json", StringComparison.OrdinalIgnoreCase)
        || fileName.StartsWith("ntuser.dat", StringComparison.OrdinalIgnoreCase);

    private static void AddSpecialFolderIfSet(List<string> targets, Environment.SpecialFolder folder)
    {
        string path = Environment.GetFolderPath(folder);
        if (!string.IsNullOrWhiteSpace(path))
        {
            targets.Add(Path.GetFullPath(path));
        }
    }

    private static bool IsPathEqualOrChild(string candidate, string root)
    {
        string trimmedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(candidate, trimmedRoot, StringComparison.OrdinalIgnoreCase)
            || candidate.StartsWith(trimmedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static void EnsureDirectoryWithoutSymlinks(string fullDirectory)
    {
        DirectoryInfo? probe = new(fullDirectory);
        while (probe is not null)
        {
            if (probe.Exists && IsReparseOrSymlink(probe))
            {
                throw new InvalidOperationException(AppLocalization.Get("Attach_DirSymlinkBlocked"));
            }

            probe = probe.Parent;
        }

        DirectoryInfo dirInfo = Directory.CreateDirectory(fullDirectory);
        ValidateAncestorChainNoSymlinks(dirInfo, "Attach_DirSymlinkBlocked");
    }

    private static void ValidateAncestorChainNoSymlinks(DirectoryInfo? start, string errorKey)
    {
        DirectoryInfo? cursor = start;
        while (cursor is not null)
        {
            if (cursor.Exists && IsReparseOrSymlink(cursor))
            {
                throw new InvalidOperationException(AppLocalization.Get(errorKey));
            }

            cursor = cursor.Parent;
        }
    }

    private static bool HasAlternateDataStreamColon(string path)
    {
        int firstColon = path.IndexOf(':', StringComparison.Ordinal);
        if (firstColon < 0)
        {
            return false;
        }

        bool validDrivePrefix = firstColon == 1 && char.IsAsciiLetter(path[0]);
        return !validDrivePrefix || path.IndexOf(':', firstColon + 1) >= 0;
    }

    private static bool HasReservedDeviceSegment(string fullPath)
    {
        foreach (string part in fullPath.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Length == 2 && part[1] == ':')
            {
                continue;
            }

            string baseSeg = part.TrimEnd('.', ' ').Split('.')[0];
            if (ReservedWindowsNames.Contains(baseSeg))
            {
                return true;
            }
        }

        return false;
    }

    // LinkTarget en .NET 11 detecta symlinks y junctions NTFS sin falsos positivos en OneDrive Files On-Demand (IO_REPARSE_TAG_CLOUD)
    private static bool IsReparseOrSymlink(FileSystemInfo info) =>
        info.LinkTarget is not null;

    private static void AssertWithinBaseDirectory(string fullBase, string candidate, string errorKey)
    {
        string prefix = fullBase.EndsWith(Path.DirectorySeparatorChar)
            ? fullBase
            : fullBase + Path.DirectorySeparatorChar;

        if (!candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(AppLocalization.Get(errorKey));
        }
    }
}
