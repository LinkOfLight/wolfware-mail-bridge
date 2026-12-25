using System.Security.Cryptography;
using System.Text;

namespace WolfWare.MailBridge.Core.Security;

public sealed class AppDataPaths
{
    private readonly Lock _dirInitLock = new();
    private bool _directoriesSecured;

    public AppDataPaths(string? rootDirectory = null, string? attachmentsDirectory = null)
    {
        string baseDir = string.IsNullOrWhiteSpace(rootDirectory)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WolfWare",
                "MailBridge")
            : rootDirectory;

        RootDirectory = Path.GetFullPath(baseDir);
        AccountsFilePath = Path.Combine(RootDirectory, "accounts.json");
        SecretsDirectory = Path.Combine(RootDirectory, "secrets");
        ActivityLogPath = Path.Combine(RootDirectory, "activity.jsonl");
        SendRateFilePath = Path.Combine(RootDirectory, "send-rate.json");
        WebMcpTokenFilePath = Path.Combine(SecretsDirectory, "web-mcp-token.dpapi");
        WebClientsFilePath = Path.Combine(RootDirectory, "web-clients.json");
        OAuthSessionsFilePath = Path.Combine(SecretsDirectory, "oauth-sessions.dpapi");

        string defaultDownloads = string.IsNullOrWhiteSpace(attachmentsDirectory)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Downloads",
                MailBridgeMetadata.ProductName)
            : attachmentsDirectory;

        DefaultAttachmentsDirectory = Path.GetFullPath(defaultDownloads);
        DefaultOutgoingAttachmentsDirectory = Path.GetFullPath(Path.Combine(DefaultAttachmentsDirectory, "Outbox"));
        StoreMutexName = BuildMutexName("Store", RootDirectory);
        ActivityMutexName = BuildMutexName("Activity", RootDirectory);
        PreferencesMutexName = BuildMutexName("Prefs", RootDirectory);
        SendRateMutexName = BuildMutexName("SendRate", RootDirectory);
        WebMcpTokenMutexName = BuildMutexName("WebToken", RootDirectory);
        WebClientsMutexName = BuildMutexName("WebClients", RootDirectory);
        OAuthSessionsMutexName = BuildMutexName("OAuthSessions", RootDirectory);
    }

    public string RootDirectory { get; }

    public string AccountsFilePath { get; }

    public string SecretsDirectory { get; }

    public string ActivityLogPath { get; }

    public string SendRateFilePath { get; }

    public string WebMcpTokenFilePath { get; }

    public string WebClientsFilePath { get; }

    public string OAuthSessionsFilePath { get; }

    public string DefaultAttachmentsDirectory { get; }

    public string DefaultOutgoingAttachmentsDirectory { get; }

    public string StoreMutexName { get; }

    public string ActivityMutexName { get; }

    public string PreferencesMutexName { get; }

    public string SendRateMutexName { get; }

    public string WebMcpTokenMutexName { get; }

    public string WebClientsMutexName { get; }

    public string OAuthSessionsMutexName { get; }

    public void EnsureDirectories()
    {
        if (_directoriesSecured && Directory.Exists(RootDirectory) && Directory.Exists(SecretsDirectory))
        {
            return;
        }

        lock (_dirInitLock)
        {
            if (_directoriesSecured && Directory.Exists(RootDirectory) && Directory.Exists(SecretsDirectory))
            {
                return;
            }

            EnsureDirectoryNotIndexed(RootDirectory);
            WindowsAclGuard.RestrictDirectoryToCurrentUser(RootDirectory);

            EnsureDirectoryNotIndexed(SecretsDirectory);
            WindowsAclGuard.RestrictDirectoryToCurrentUser(SecretsDirectory);
            _directoriesSecured = true;
        }
    }

    public static void EnsureDirectoryNotIndexed(string directoryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
        DirectoryInfo info = Directory.CreateDirectory(directoryPath);

        if (OperatingSystem.IsWindows())
        {
            FileAttributes attrs = info.Attributes;
            if ((attrs & FileAttributes.NotContentIndexed) == 0)
            {
                info.Attributes = attrs | FileAttributes.NotContentIndexed;
            }
        }
    }

    private static string BuildMutexName(string scope, string path)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant()));
        string token = Convert.ToHexString(hash.AsSpan(0, 8));
        return $"Local\\WolfWare.MailBridge.{scope}.{token}";
    }
}
