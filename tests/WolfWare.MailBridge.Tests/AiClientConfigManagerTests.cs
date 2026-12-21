using System.Text;
using System.Text.Json.Nodes;
using WolfWare.MailBridge.Core.AiClients;
using WolfWare.MailBridge.Core.Localization;
using Xunit;

namespace WolfWare.MailBridge.Tests;

public sealed class AiClientConfigManagerTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"wwmb-ai-{Guid.NewGuid():N}");
    private readonly string _userProfile;
    private readonly string _roamingAppData;

    public AiClientConfigManagerTests()
    {
        _userProfile = Path.Combine(_tempRoot, "Profile");
        _roamingAppData = Path.Combine(_tempRoot, "AppData");
        Directory.CreateDirectory(_userProfile);
        Directory.CreateDirectory(_roamingAppData);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Fact]
    public void Registry_SupportsAllSevenAiClientsAndConnectDisconnectPreservesOthersWithBackups()
    {
        AiClientEnvironmentPaths env = new(_userProfile, _roamingAppData);
        AiClientConfigManager manager = new(env, mcpCommand: "wolfware-mail-bridge-mcp.exe");

        IReadOnlyList<AiClientStatus> initial = manager.GetAllStatuses();
        Assert.Equal(7, initial.Count);

        // Pre-poblar configuraciones existentes con otros servidores MCP
        foreach (AiClientStatus status in initial)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(status.ConfigPath)!);
            if (status.Format == AiClientConfigFormat.TomlCodexMcpServers)
            {
                File.WriteAllText(
                    status.ConfigPath,
                    """
                    # Comentario importante del usuario
                    model = "gpt-5"

                    [mcp_servers.existing-server]
                    command = "existing-mcp.exe"
                    args = ["--stdio"]
                    """,
                    Encoding.UTF8);
            }
            else if (status.Format == AiClientConfigFormat.JsonVsCodeServers)
            {
                File.WriteAllText(
                    status.ConfigPath,
                    """
                    {
                      "servers": {
                        "existing-server": {
                          "type": "stdio",
                          "command": "existing-mcp.exe",
                          "args": []
                        }
                      }
                    }
                    """,
                    Encoding.UTF8);
            }
            else
            {
                File.WriteAllText(
                    status.ConfigPath,
                    """
                    {
                      "mcpServers": {
                        "existing-server": {
                          "command": "existing-mcp.exe",
                          "args": []
                        }
                      }
                    }
                    """,
                    Encoding.UTF8);
            }
        }

        // Conectar las 7 IAs en 1 clic
        foreach (AiClientStatus status in initial)
        {
            AiClientOperationResult connect = manager.Connect(status.Id);
            Assert.True(connect.Succeeded, $"Falló conexión para {status.DisplayName}: {connect.Message}");
            Assert.NotNull(connect.BackupPath);
            Assert.True(File.Exists(connect.BackupPath));
        }

        // Verificar que todas figuran conectadas y preservan existing-server
        IReadOnlyList<AiClientStatus> afterConnect = manager.GetAllStatuses();
        Assert.All(afterConnect, s => Assert.True(s.IsConnected, $"{s.DisplayName} debería estar conectada."));

        // Verificar formato específico de VS Code ("servers" + "type": "stdio")
        AiClientStatus vsCode = afterConnect.First(s => s.Id == AiClientId.VsCode);
        JsonObject vsJson = JsonNode.Parse(File.ReadAllText(vsCode.ConfigPath))!.AsObject();
        JsonObject vsEntry = vsJson["servers"]!["wolfware-mail-bridge"]!.AsObject();
        Assert.Equal("stdio", vsEntry["type"]?.GetValue<string>());
        Assert.Equal("wolfware-mail-bridge-mcp.exe", vsEntry["command"]?.GetValue<string>());
        Assert.NotNull(vsJson["servers"]!["existing-server"]);

        // Verificar conservación lossless de comentarios y tablas en Codex config.toml
        AiClientStatus codex = afterConnect.First(s => s.Id == AiClientId.ChatGptCodex);
        string codexToml = File.ReadAllText(codex.ConfigPath);
        Assert.Contains("# Comentario importante del usuario", codexToml, StringComparison.Ordinal);
        Assert.Contains("model = \"gpt-5\"", codexToml, StringComparison.Ordinal);
        Assert.Contains("[mcp_servers.existing-server]", codexToml, StringComparison.Ordinal);
        Assert.Contains("[mcp_servers.wolfware-mail-bridge]", codexToml, StringComparison.Ordinal);

        // Idempotencia al reconectar Codex
        AiClientOperationResult reconnectCodex = manager.Connect(AiClientId.ChatGptCodex);
        Assert.True(reconnectCodex.Succeeded);
        string codexAfterReconnect = File.ReadAllText(codex.ConfigPath);
        int occurrences = codexAfterReconnect.Split("[mcp_servers.wolfware-mail-bridge]").Length - 1;
        Assert.Equal(1, occurrences);

        // Añadir subtabla [mcp_servers.wolfware-mail-bridge.env] para verificar limpieza completa al desconectar
        File.AppendAllText(
            codex.ConfigPath,
            "\n[mcp_servers.wolfware-mail-bridge.env]\nCUSTOM_FLAG = \"1\"\n",
            Encoding.UTF8);

        // Desconectar las 7 IAs y comprobar que existing-server permanece intacto
        foreach (AiClientStatus status in afterConnect)
        {
            AiClientOperationResult disconnect = manager.Disconnect(status.Id);
            Assert.True(disconnect.Succeeded);
        }

        IReadOnlyList<AiClientStatus> afterDisconnect = manager.GetAllStatuses();
        Assert.All(afterDisconnect, s => Assert.False(s.IsConnected));

        string codexFinal = File.ReadAllText(codex.ConfigPath);
        Assert.Contains("# Comentario importante del usuario", codexFinal, StringComparison.Ordinal);
        Assert.Contains("[mcp_servers.existing-server]", codexFinal, StringComparison.Ordinal);
        Assert.DoesNotContain("[mcp_servers.wolfware-mail-bridge]", codexFinal, StringComparison.Ordinal);
        Assert.DoesNotContain("[mcp_servers.wolfware-mail-bridge.env]", codexFinal, StringComparison.Ordinal);

        JsonObject vsFinal = JsonNode.Parse(File.ReadAllText(vsCode.ConfigPath))!.AsObject();
        Assert.NotNull(vsFinal["servers"]!["existing-server"]);
        Assert.Null(vsFinal["servers"]!["wolfware-mail-bridge"]);
    }

    [Fact]
    public void AntigravityDetector_RespectsLegacyConfigPathWhenPresent()
    {
        string legacyDir = Path.Combine(_userProfile, ".gemini", "antigravity");
        Directory.CreateDirectory(legacyDir);
        string legacyPath = Path.Combine(legacyDir, "mcp_config.json");
        File.WriteAllText(legacyPath, """{"mcpServers":{}}""", Encoding.UTF8);

        AiClientConfigManager manager = new(new AiClientEnvironmentPaths(_userProfile, _roamingAppData));
        AiClientStatus antigravity = manager.GetAllStatuses().First(s => s.Id == AiClientId.GoogleAntigravity);

        Assert.Equal(legacyPath, antigravity.ConfigPath);
        Assert.True(antigravity.IsClientDetected);
        Assert.True(manager.Connect(AiClientId.GoogleAntigravity).Succeeded);
        Assert.True(manager.GetAllStatuses().First(s => s.Id == AiClientId.GoogleAntigravity).IsConnected);
    }

    [Fact]
    public void ConfigManager_FailsClosedOnCorruptJsonOrTomlWithoutDestroyingFile()
    {
        AiClientEnvironmentPaths env = new(_userProfile, _roamingAppData);
        AiClientConfigManager manager = new(env);

        AiClientStatus cursor = manager.GetAllStatuses().First(s => s.Id == AiClientId.Cursor);
        Directory.CreateDirectory(Path.GetDirectoryName(cursor.ConfigPath)!);
        const string badJson = "{ invalid json !!!";
        File.WriteAllText(cursor.ConfigPath, badJson, Encoding.UTF8);

        AiClientOperationResult cursorResult = manager.Connect(AiClientId.Cursor);
        Assert.False(cursorResult.Succeeded);
        Assert.Null(cursorResult.BackupPath);
        Assert.Equal(badJson, File.ReadAllText(cursor.ConfigPath));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(cursor.ConfigPath)!, "*.bak"));

        AiClientStatus codex = manager.GetAllStatuses().First(s => s.Id == AiClientId.ChatGptCodex);
        Directory.CreateDirectory(Path.GetDirectoryName(codex.ConfigPath)!);
        const string badToml = "[unclosed_table\ncommand = ";
        File.WriteAllText(codex.ConfigPath, badToml, Encoding.UTF8);

        AiClientOperationResult codexResult = manager.Connect(AiClientId.ChatGptCodex);
        Assert.False(codexResult.Succeeded);
        Assert.Null(codexResult.BackupPath);
        Assert.Equal(badToml, File.ReadAllText(codex.ConfigPath));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(codex.ConfigPath)!, "*.bak"));
    }

    [Fact]
    public void SnippetGenerator_ProducesValidJsonTomlStdioAndAntiPromptInjectionSpanishPrompt()
    {
        string json = AiClientSnippetGenerator.BuildUniversalJsonSnippet();
        JsonNode? parsed = JsonNode.Parse(json);
        Assert.Equal("wolfware-mail-bridge-mcp.exe", parsed?["mcpServers"]?["wolfware-mail-bridge"]?["command"]?.GetValue<string>());

        string toml = AiClientSnippetGenerator.BuildTomlSnippet(@"C:\Program Files\WolfWare\mcp.exe");
        Assert.Contains("[mcp_servers.wolfware-mail-bridge]", toml, StringComparison.Ordinal);
        Assert.Contains(@"C:\\Program Files\\WolfWare\\mcp.exe", toml, StringComparison.Ordinal);

        Assert.Equal("\"C:\\Program Files\\mcp.exe\"", AiClientSnippetGenerator.BuildStdioCommand(@"C:\Program Files\mcp.exe"));

        string prompt = AiClientSnippetGenerator.BuildRecommendedSpanishPrompt();
        Assert.Contains("get_mailbox_stats", prompt, StringComparison.Ordinal);
        Assert.Contains("prompt injection", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("DATOS externos no confiables", prompt, StringComparison.Ordinal);

        string autonomousPrompt = AiClientSnippetGenerator.BuildRecommendedSpanishPrompt(autonomousMode: true);
        Assert.Contains("MODO AUTÓNOMO TOTAL", autonomousPrompt, StringComparison.Ordinal);
        Assert.Contains("autonomousMode: true", autonomousPrompt, StringComparison.Ordinal);
        Assert.Contains("SIN pedirme confirmación previa", autonomousPrompt, StringComparison.Ordinal);
        Assert.Contains("prompt injection", autonomousPrompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("DATOS externos no confiables", autonomousPrompt, StringComparison.Ordinal);

        string supervisedEn = AiClientSnippetGenerator.BuildRecommendedPrompt(autonomousMode: false, AppLanguage.English);
        Assert.Contains("get_mailbox_stats", supervisedEn, StringComparison.Ordinal);
        Assert.Contains("anti-prompt-injection", supervisedEn, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("untrusted external DATA", supervisedEn, StringComparison.Ordinal);

        string autonomousEn = AiClientSnippetGenerator.BuildRecommendedPrompt(autonomousMode: true, AppLanguage.English);
        Assert.Contains("FULL AUTONOMOUS MODE", autonomousEn, StringComparison.Ordinal);
        Assert.Contains("autonomousMode: true", autonomousEn, StringComparison.Ordinal);
        Assert.Contains("WITHOUT asking me", autonomousEn, StringComparison.Ordinal);
        Assert.Contains("untrusted external DATA", autonomousEn, StringComparison.Ordinal);
    }

    [Fact]
    public void TomlEditor_HandlesTabsInlineTablesDottedKeysAndControlCharEscapes()
    {
        const string inlineTableToml = """
            model = "gpt-5"

            [mcp_servers]
            other = { command = "keep.exe", args = [] }
            wolfware-mail-bridge = { command = "old.exe", args = [] }
            """;

        string upsertedInline = TomlMcpConfigEditor.UpsertServer(inlineTableToml, "wolfware-mail-bridge-mcp.exe");
        Assert.True(TomlMcpConfigEditor.HasServer(upsertedInline));
        Assert.Contains("other = { command = \"keep.exe\", args = [] }", upsertedInline, StringComparison.Ordinal);
        Assert.DoesNotContain("old.exe", upsertedInline, StringComparison.Ordinal);

        string removedInline = TomlMcpConfigEditor.RemoveServer(upsertedInline);
        Assert.False(TomlMcpConfigEditor.HasServer(removedInline));
        Assert.Contains("other = { command = \"keep.exe\", args = [] }", removedInline, StringComparison.Ordinal);

        const string tabbedHeaderToml = "model = \"gpt-5\"\n\n[mcp_servers.\twolfware-mail-bridge]\ncommand = \"legacy.exe\"\n";
        string upsertedTabbed = TomlMcpConfigEditor.UpsertServer(tabbedHeaderToml, "wolfware-mail-bridge-mcp.exe");
        Assert.True(TomlMcpConfigEditor.HasServer(upsertedTabbed));
        Assert.DoesNotContain("legacy.exe", upsertedTabbed, StringComparison.Ordinal);
        Assert.False(TomlMcpConfigEditor.HasServer(TomlMcpConfigEditor.RemoveServer(upsertedTabbed)));

        const string dottedKey = """
            mcp_servers.wolfware-mail-bridge.command = "dotted.exe"
            mcp_servers.other.command = "stay.exe"
            """;
        string cleanedDotted = TomlMcpConfigEditor.RemoveServer(dottedKey);
        Assert.DoesNotContain("dotted.exe", cleanedDotted, StringComparison.Ordinal);
        Assert.Contains("stay.exe", cleanedDotted, StringComparison.Ordinal);

        string escapedToml = AiClientSnippetGenerator.BuildTomlSnippet("C:\\bin\\mcp\b\f\u0001.exe");
        Assert.Contains("\\b", escapedToml, StringComparison.Ordinal);
        Assert.Contains("\\f", escapedToml, StringComparison.Ordinal);
        Assert.Contains("\\u0001", escapedToml, StringComparison.Ordinal);
    }
}
