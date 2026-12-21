namespace WolfWare.MailBridge.Core.AiClients;

public enum AiClientId
{
    ChatGptCodex = 0,
    GoogleAntigravity = 1,
    ClaudeDesktop = 2,
    ClaudeCode = 3,
    Cursor = 4,
    VsCode = 5,
    Windsurf = 6,
}

public enum AiClientConfigFormat
{
    JsonMcpServers = 0,
    JsonVsCodeServers = 1,
    TomlCodexMcpServers = 2,
}

public sealed record AiClientDescriptor(
    AiClientId Id,
    string DisplayName,
    string Subtitle,
    AiClientConfigFormat Format,
    string PrimaryConfigPath,
    string? LegacyConfigPath = null);

public sealed record AiClientStatus(
    AiClientId Id,
    string DisplayName,
    string Subtitle,
    AiClientConfigFormat Format,
    string ConfigPath,
    bool IsClientDetected,
    bool IsConnected,
    string StatusMessage);

public sealed record AiClientOperationResult(
    bool Succeeded,
    string Message,
    string? BackupPath = null);
