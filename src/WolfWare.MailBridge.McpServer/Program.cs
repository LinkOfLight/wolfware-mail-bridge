using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using WolfWare.MailBridge.Core;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;
using WolfWare.MailBridge.McpServer;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

// Protocolo MCP stdio: 0 bytes de trazas en stdout; todos los logs van exclusivamente a stderr tras pasar por LogScrubber.
builder.Logging.ClearProviders();
builder.Logging.AddConsoleFormatter<ScrubbingConsoleFormatter, ConsoleFormatterOptions>();
builder.Logging.AddConsole(options =>
{
    options.FormatterName = ScrubbingConsoleFormatter.FormatterName;
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

builder.Services.AddMailBridgeCore();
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
await host.RunAsync().ConfigureAwait(false);
