using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Mail;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.AiClients;

public sealed class AiClientConfigManager
{
    private static readonly JsonDocumentOptions ReadJsonOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteJsonOptions = new()
    {
        WriteIndented = true,
    };

    private readonly AiClientEnvironmentPaths _env;
    private readonly TimeProvider _timeProvider;
    private readonly string _mcpCommand;

    public AiClientConfigManager(
        AiClientEnvironmentPaths? env = null,
        TimeProvider? timeProvider = null,
        string? mcpCommand = null)
    {
        _env = env ?? new AiClientEnvironmentPaths();
        _timeProvider = timeProvider ?? TimeProvider.System;
        _mcpCommand = string.IsNullOrWhiteSpace(mcpCommand)
            ? ResolveDefaultMcpCommand()
            : mcpCommand.Trim();
    }

    public string McpCommand => _mcpCommand;

    public IReadOnlyList<AiClientStatus> GetAllStatuses()
    {
        IReadOnlyList<AiClientDescriptor> descriptors = AiClientRegistry.GetDescriptors(_env);
        List<AiClientStatus> statuses = new(descriptors.Count);

        foreach (AiClientDescriptor descriptor in descriptors)
        {
            string activePath = ResolveActiveConfigPath(descriptor);
            bool detected = IsClientDetected(descriptor, activePath);
            bool connected = IsConnectedInFile(activePath, descriptor.Format);

            string statusMessage = (detected, connected) switch
            {
                (_, true) => AppLocalization.Get("Ai_Status_Connected"),
                (true, false) => AppLocalization.Get("Ai_Status_Detected"),
                (false, false) => AppLocalization.Get("Ai_Status_NotDetected"),
            };

            statuses.Add(new AiClientStatus(
                descriptor.Id,
                descriptor.DisplayName,
                descriptor.Subtitle,
                descriptor.Format,
                activePath,
                detected,
                connected,
                statusMessage));
        }

        return statuses;
    }

    public AiClientOperationResult Connect(AiClientId clientId)
    {
        AiClientDescriptor descriptor = GetDescriptor(clientId);
        string configPath = ResolveActiveConfigPath(descriptor);

        try
        {
            AttachmentPathGuard.AssertPathNotSymlinkOrJunction(configPath, AppLocalization.Get("Attach_DirSymlinkBlocked"));

            // Validar y generar contenido ANTES de crear .bak (sin huérfanos en archivos corruptos)
            string existing = ReadExistingOrEmpty(configPath);
            string updatedContent = descriptor.Format switch
            {
                AiClientConfigFormat.JsonMcpServers => UpsertJsonServer(existing, "mcpServers", includeStdioType: false),
                AiClientConfigFormat.JsonVsCodeServers => UpsertJsonServer(existing, "servers", includeStdioType: true),
                AiClientConfigFormat.TomlCodexMcpServers => TomlMcpConfigEditor.UpsertServer(existing, _mcpCommand),
                _ => throw new ArgumentOutOfRangeException(nameof(clientId), descriptor.Format, "Unsupported format."),
            };

            string? parentDir = Path.GetDirectoryName(configPath);
            if (!string.IsNullOrWhiteSpace(parentDir))
            {
                Directory.CreateDirectory(parentDir);
                AttachmentPathGuard.AssertPathNotSymlinkOrJunction(parentDir, AppLocalization.Get("Attach_DirSymlinkBlocked"));
            }

            string? backupPath = CreateBackupIfExists(configPath);
            WriteAtomically(configPath, updatedContent);

            string backupNote = backupPath is null
                ? string.Empty
                : AppLocalization.Format("Ai_Connect_BackupNote", Path.GetFileName(backupPath));

            return new AiClientOperationResult(
                Succeeded: true,
                Message: AppLocalization.Format("Ai_Connect_Success", descriptor.DisplayName, backupNote),
                BackupPath: backupPath);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return new AiClientOperationResult(
                Succeeded: false,
                Message: AppLocalization.Format("Ai_Connect_Error", descriptor.DisplayName));
        }
    }

    public AiClientOperationResult Disconnect(AiClientId clientId)
    {
        AiClientDescriptor descriptor = GetDescriptor(clientId);
        string configPath = ResolveActiveConfigPath(descriptor);

        if (!File.Exists(configPath))
        {
            return new AiClientOperationResult(
                Succeeded: true,
                Message: AppLocalization.Format("Ai_Disconnect_Already", descriptor.DisplayName));
        }

        try
        {
            AttachmentPathGuard.AssertPathNotSymlinkOrJunction(configPath, AppLocalization.Get("Attach_DirSymlinkBlocked"));

            string existing = AtomicFileStorage.ReadAllTextShared(configPath);
            string updatedContent = descriptor.Format switch
            {
                AiClientConfigFormat.JsonMcpServers => RemoveJsonServer(existing, "mcpServers"),
                AiClientConfigFormat.JsonVsCodeServers => RemoveJsonServer(existing, "servers"),
                AiClientConfigFormat.TomlCodexMcpServers => TomlMcpConfigEditor.RemoveServer(existing),
                _ => throw new ArgumentOutOfRangeException(nameof(clientId), descriptor.Format, "Unsupported format."),
            };

            string? backupPath = CreateBackupIfExists(configPath);
            WriteAtomically(configPath, updatedContent);

            return new AiClientOperationResult(
                Succeeded: true,
                Message: AppLocalization.Format("Ai_Disconnect_Success", descriptor.DisplayName),
                BackupPath: backupPath);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return new AiClientOperationResult(
                Succeeded: false,
                Message: AppLocalization.Format("Ai_Disconnect_Error", descriptor.DisplayName));
        }
    }

    private static string ResolveDefaultMcpCommand()
    {
        string windowsAppsAlias = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft",
            "WindowsApps",
            AiClientRegistry.DefaultMsixAliasCommand);

        if (File.Exists(windowsAppsAlias))
        {
            return windowsAppsAlias;
        }

        string directExe = Path.Combine(AppContext.BaseDirectory, "WolfWare.MailBridge.McpServer.exe");
        if (File.Exists(directExe))
        {
            return directExe;
        }

        string siblingExe = Path.Combine(AppContext.BaseDirectory, "McpServer", "WolfWare.MailBridge.McpServer.exe");
        if (File.Exists(siblingExe))
        {
            return siblingExe;
        }

        return AiClientRegistry.DefaultMsixAliasCommand;
    }

    private AiClientDescriptor GetDescriptor(AiClientId id) =>
        AiClientRegistry.GetDescriptors(_env).First(d => d.Id == id);

    private static string ResolveActiveConfigPath(AiClientDescriptor descriptor)
    {
        if (File.Exists(descriptor.PrimaryConfigPath))
        {
            return descriptor.PrimaryConfigPath;
        }

        if (!string.IsNullOrWhiteSpace(descriptor.LegacyConfigPath) && File.Exists(descriptor.LegacyConfigPath))
        {
            return descriptor.LegacyConfigPath;
        }

        return descriptor.PrimaryConfigPath;
    }

    private static bool IsClientDetected(AiClientDescriptor descriptor, string activePath)
    {
        if (File.Exists(activePath))
        {
            return true;
        }

        string? parentDir = Path.GetDirectoryName(activePath);
        if (!string.IsNullOrWhiteSpace(parentDir) && Directory.Exists(parentDir))
        {
            if (descriptor.Id == AiClientId.ClaudeCode)
            {
                return Directory.Exists(Path.Combine(parentDir, ".claude"));
            }

            return true;
        }

        return false;
    }

    private static bool IsConnectedInFile(string configPath, AiClientConfigFormat format)
    {
        if (!File.Exists(configPath))
        {
            return false;
        }

        try
        {
            string content = AtomicFileStorage.ReadAllTextShared(configPath);
            if (string.IsNullOrWhiteSpace(content))
            {
                return false;
            }

            return format switch
            {
                AiClientConfigFormat.JsonMcpServers => HasJsonServer(content, "mcpServers"),
                AiClientConfigFormat.JsonVsCodeServers => HasJsonServer(content, "servers"),
                AiClientConfigFormat.TomlCodexMcpServers => TomlMcpConfigEditor.HasServer(content),
                _ => false,
            };
        }
        catch (Exception ex) when (ex is JsonException or FormatException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool HasJsonServer(string content, string rootKey)
    {
        JsonNode? root = JsonNode.Parse(content, documentOptions: ReadJsonOptions);
        return root is JsonObject obj
            && obj[rootKey] is JsonObject servers
            && servers.ContainsKey(AiClientRegistry.ServerKey);
    }

    private string UpsertJsonServer(string existingContent, string rootKey, bool includeStdioType)
    {
        JsonObject root = ParseOrCreateJsonObject(existingContent);
        JsonObject servers;
        if (root[rootKey] is JsonObject existingServers)
        {
            servers = existingServers;
        }
        else if (root[rootKey] is null)
        {
            servers = [];
            root[rootKey] = servers;
        }
        else
        {
            throw new InvalidDataException($"The '{rootKey}' property is not a valid JSON object.");
        }

        JsonObject entry = [];
        if (includeStdioType)
        {
            entry["type"] = "stdio";
        }

        entry["command"] = _mcpCommand;
        entry["args"] = new JsonArray();

        servers[AiClientRegistry.ServerKey] = entry;
        return root.ToJsonString(WriteJsonOptions) + "\n";
    }

    private static string RemoveJsonServer(string existingContent, string rootKey)
    {
        JsonObject root = ParseOrCreateJsonObject(existingContent);
        if (root[rootKey] is JsonObject servers)
        {
            servers.Remove(AiClientRegistry.ServerKey);
        }

        return root.ToJsonString(WriteJsonOptions) + "\n";
    }

    private static JsonObject ParseOrCreateJsonObject(string existingContent)
    {
        if (string.IsNullOrWhiteSpace(existingContent))
        {
            return [];
        }

        JsonNode? parsed = JsonNode.Parse(existingContent, documentOptions: ReadJsonOptions);
        if (parsed is not JsonObject obj)
        {
            throw new InvalidDataException("The JSON configuration root must be an object.");
        }

        return obj;
    }

    private static string ReadExistingOrEmpty(string path) =>
        File.Exists(path) ? AtomicFileStorage.ReadAllTextShared(path) : string.Empty;

    private string? CreateBackupIfExists(string configPath)
    {
        if (!File.Exists(configPath))
        {
            return null;
        }

        string stamp = _timeProvider.GetUtcNow().ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        string backupPath = $"{configPath}.{stamp}.bak";
        int suffix = 1;
        while (File.Exists(backupPath))
        {
            backupPath = $"{configPath}.{stamp}.{suffix}.bak";
            suffix++;
        }

        AtomicFileStorage.CopyFileWithAcl(configPath, backupPath);
        return backupPath;
    }

    private static void WriteAtomically(string targetPath, string content) =>
        AtomicFileStorage.WriteTextAtomically(targetPath, content, restrictAcl: true);
}
