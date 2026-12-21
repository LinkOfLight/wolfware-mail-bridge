using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.AiClients;

public sealed class AiClientEnvironmentPaths
{
    public AiClientEnvironmentPaths(string? userProfile = null, string? roamingAppData = null)
    {
        UserProfile = string.IsNullOrWhiteSpace(userProfile)
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            : Path.GetFullPath(userProfile);

        RoamingAppData = string.IsNullOrWhiteSpace(roamingAppData)
            ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
            : Path.GetFullPath(roamingAppData);
    }

    public string UserProfile { get; }

    public string RoamingAppData { get; }
}

public static class AiClientRegistry
{
    public const string ServerKey = MailBridgeMetadata.Slug;
    public const string DefaultMsixAliasCommand = "wolfware-mail-bridge-mcp.exe";

    public static IReadOnlyList<AiClientDescriptor> GetDescriptors(AiClientEnvironmentPaths env)
    {
        ArgumentNullException.ThrowIfNull(env);

        return
        [
            new AiClientDescriptor(
                AiClientId.ChatGptCodex,
                "ChatGPT Desktop / Codex App & Codex CLI",
                AppLocalization.Get("Ai_Subtitle_Codex"),
                AiClientConfigFormat.TomlCodexMcpServers,
                Path.Combine(env.UserProfile, ".codex", "config.toml")),

            new AiClientDescriptor(
                AiClientId.GoogleAntigravity,
                "Google Antigravity",
                AppLocalization.Get("Ai_Subtitle_Antigravity"),
                AiClientConfigFormat.JsonMcpServers,
                Path.Combine(env.UserProfile, ".gemini", "config", "mcp_config.json"),
                LegacyConfigPath: Path.Combine(env.UserProfile, ".gemini", "antigravity", "mcp_config.json")),

            new AiClientDescriptor(
                AiClientId.ClaudeDesktop,
                "Claude Desktop",
                AppLocalization.Get("Ai_Subtitle_ClaudeDesktop"),
                AiClientConfigFormat.JsonMcpServers,
                Path.Combine(env.RoamingAppData, "Claude", "claude_desktop_config.json")),

            new AiClientDescriptor(
                AiClientId.ClaudeCode,
                "Claude Code",
                AppLocalization.Get("Ai_Subtitle_ClaudeCode"),
                AiClientConfigFormat.JsonMcpServers,
                Path.Combine(env.UserProfile, ".claude.json")),

            new AiClientDescriptor(
                AiClientId.Cursor,
                "Cursor",
                AppLocalization.Get("Ai_Subtitle_Cursor"),
                AiClientConfigFormat.JsonMcpServers,
                Path.Combine(env.UserProfile, ".cursor", "mcp.json")),

            new AiClientDescriptor(
                AiClientId.VsCode,
                "VS Code (GitHub Copilot / MCP)",
                AppLocalization.Get("Ai_Subtitle_VsCode"),
                AiClientConfigFormat.JsonVsCodeServers,
                Path.Combine(env.RoamingAppData, "Code", "User", "mcp.json")),

            new AiClientDescriptor(
                AiClientId.Windsurf,
                "Windsurf",
                AppLocalization.Get("Ai_Subtitle_Windsurf"),
                AiClientConfigFormat.JsonMcpServers,
                Path.Combine(env.UserProfile, ".codeium", "windsurf", "mcp_config.json")),
        ];
    }
}
