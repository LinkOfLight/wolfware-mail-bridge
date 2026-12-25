using System.Text;

namespace WolfWare.MailBridge.Core.Security;

public static class AtomicFileStorage
{
    private const int MaxMoveAttempts = 3;
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static string ReadAllTextShared(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    public static byte[] ReadAllBytesShared(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using MemoryStream buffer = new();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    public static string[] ReadAllLinesShared(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        List<string> lines = [];
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        while (reader.ReadLine() is string line)
        {
            lines.Add(line);
        }

        return [.. lines];
    }

    public static void WriteTextAtomically(
        string targetPath,
        string content,
        bool restrictAcl = true,
        bool notContentIndexed = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);
        ArgumentNullException.ThrowIfNull(content);
        string tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, content, Utf8NoBom);
            ApplyFileProtections(tempPath, restrictAcl, notContentIndexed);
            MoveWithRetry(tempPath, targetPath);
        }
        catch
        {
            TryDeleteQuietly(tempPath);
            throw;
        }
    }

    public static void WriteLinesAtomically(
        string targetPath,
        IEnumerable<string> lines,
        bool restrictAcl = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);
        ArgumentNullException.ThrowIfNull(lines);
        string tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllLines(tempPath, lines, Utf8NoBom);
            ApplyFileProtections(tempPath, restrictAcl, notContentIndexed: false);
            MoveWithRetry(tempPath, targetPath);
        }
        catch
        {
            TryDeleteQuietly(tempPath);
            throw;
        }
    }

    public static void WriteBytesAtomically(
        string targetPath,
        byte[] data,
        bool restrictAcl = true,
        bool notContentIndexed = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);
        ArgumentNullException.ThrowIfNull(data);
        string tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(tempPath, data);
            ApplyFileProtections(tempPath, restrictAcl, notContentIndexed);
            MoveWithRetry(tempPath, targetPath);
        }
        catch
        {
            TryDeleteQuietly(tempPath);
            throw;
        }
    }

    public static void CopyFileWithAcl(string sourcePath, string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        File.Copy(sourcePath, destinationPath, overwrite: false);
        WindowsAclGuard.RestrictFileToCurrentUser(destinationPath);
    }

    private static void ApplyFileProtections(string tempPath, bool restrictAcl, bool notContentIndexed)
    {
        if (OperatingSystem.IsWindows() && notContentIndexed)
        {
            File.SetAttributes(tempPath, FileAttributes.NotContentIndexed);
        }

        if (restrictAcl)
        {
            WindowsAclGuard.RestrictFileToCurrentUser(tempPath);
        }
    }

    private static void MoveWithRetry(string sourceTempPath, string destinationPath)
    {
        for (int attempt = 1; attempt <= MaxMoveAttempts; attempt++)
        {
            try
            {
                File.Move(sourceTempPath, destinationPath, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < MaxMoveAttempts)
            {
                Thread.Sleep(attempt * 30);
            }
        }
    }

    private static void TryDeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException ex)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }
}
