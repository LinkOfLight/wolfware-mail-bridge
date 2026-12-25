using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using WolfWare.MailBridge.Core;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;
using WolfWare.MailBridge.McpServer;

if (WebMcpHostRunner.TryParseHttpOptions(args, out int httpPort))
{
    await WebMcpHostRunner.RunAsync(httpPort, args).ConfigureAwait(false);
    return;
}

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

// Protocolo MCP stdio: 0 bytes de trazas en stdout; todos los logs van exclusivamente a stderr tras pasar por LogScrubber.
builder.Logging.ClearProviders();
builder.Logging.AddConsoleFormatter<ScrubbingConsoleFormatter, ConsoleFormatterOptions>();
builder.Logging.AddConsole(options =>
{
    options.FormatterName = ScrubbingConsoleFormatter.FormatterName;
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

builder.Services.AddMailBridgeCore(executionOrigin: MailExecutionOrigin.McpAi);
builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new()
        {
            Name = MailBridgeMetadata.Slug,
            Version = MailBridgeMetadata.Version,
        };
    })
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

using IHost host = builder.Build();
AppPreferencesStore prefsStore = host.Services.GetRequiredService<AppPreferencesStore>();
AppLocalization.Configure(prefsStore.Load().Language);

// Opcional: --account <id-o-email> aísla esta instancia stdio a un único buzón en equipos compartidos
string? pinnedSelector = WebMcpHostRunner.TryParsePinnedAccountSelector(args);
if (!string.IsNullOrWhiteSpace(pinnedSelector))
{
    AccountStore accountStore = host.Services.GetRequiredService<AccountStore>();
    MailAccount? pinnedAccount = await accountStore.ResolveAccountAsync(pinnedSelector).ConfigureAwait(false);
    HashSet<string> allowedIds = pinnedAccount is not null
        ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) { pinnedAccount.Id }
        : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    string label = pinnedAccount is not null ? $"MCP stdio · {pinnedAccount.FriendlyLabel}" : $"MCP stdio · {pinnedSelector}";
    McpCallerScopeAmbient.SetDefaultProcessScope(new McpCallerScope(label, allowedIds));
}

await host.RunAsync().ConfigureAwait(false);
