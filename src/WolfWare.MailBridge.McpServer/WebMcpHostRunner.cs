using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using WolfWare.MailBridge.Core;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.McpServer;

internal static class WebMcpHostRunner
{
    public static bool TryParseHttpOptions(string[] args, out int port)
    {
        port = AppPreferencesStore.DefaultWebMcpPort;
        bool isHttp = false;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (string.Equals(arg, "--http", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "--streamable-http", StringComparison.OrdinalIgnoreCase))
            {
                isHttp = true;
            }
            else if (string.Equals(arg, "--port", StringComparison.OrdinalIgnoreCase)
                && i + 1 < args.Length
                && int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedPort))
            {
                port = AppPreferencesStore.NormalizeWebMcpPort(parsedPort);
                i++;
            }
            else if (arg.StartsWith("--port=", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(arg["--port=".Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int inlinePort))
            {
                port = AppPreferencesStore.NormalizeWebMcpPort(inlinePort);
            }
        }

        return isHttp;
    }

    public static string? TryParsePinnedAccountSelector(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (string.Equals(arg, "--account", StringComparison.OrdinalIgnoreCase)
                && i + 1 < args.Length
                && !string.IsNullOrWhiteSpace(args[i + 1]))
            {
                return args[i + 1].Trim();
            }

            if (arg.StartsWith("--account=", StringComparison.OrdinalIgnoreCase))
            {
                string value = arg["--account=".Length..].Trim();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }
        }

        return null;
    }

    public static async Task RunAsync(int requestedPort, string[] args)
    {
        int port = AppPreferencesStore.NormalizeWebMcpPort(requestedPort);

        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        builder.Logging.ClearProviders();
        builder.Logging.AddConsoleFormatter<ScrubbingConsoleFormatter, ConsoleFormatterOptions>();
        builder.Logging.AddConsole(options =>
        {
            options.FormatterName = ScrubbingConsoleFormatter.FormatterName;
            options.LogToStandardErrorThreshold = LogLevel.Trace;
        });

        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Listen(IPAddress.Loopback, port);
        });

        builder.Services.AddMailBridgeCore(executionOrigin: MailExecutionOrigin.McpAi);
        builder.Services.AddSingleton<OAuth21SessionStore>();
        builder.Services
            .AddMcpServer(options =>
            {
                options.ServerInfo = new()
                {
                    Name = MailBridgeMetadata.Slug,
                    Version = MailBridgeMetadata.Version,
                };
            })
            .WithHttpTransport()
            .WithToolsFromAssembly();

        await using WebApplication app = builder.Build();

        AppPreferencesStore prefsStore = app.Services.GetRequiredService<AppPreferencesStore>();
        AppLocalization.Configure(prefsStore.Load().Language);

        // Asegurar existencia de token DPAPI antes de abrir el puerto loopback
        WebMcpTokenStore masterTokenStore = app.Services.GetRequiredService<WebMcpTokenStore>();
        WebMcpClientProfileStore profileStore = app.Services.GetRequiredService<WebMcpClientProfileStore>();
        OAuth21SessionStore oauthStore = app.Services.GetRequiredService<OAuth21SessionStore>();
        _ = masterTokenStore.GetOrCreateToken();

        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase))
            {
                McpCallerScope? callerScope = await StreamableHttpSecurityGate
                    .ValidateMcpRequestAsync(context, masterTokenStore, profileStore, oauthStore, prefsStore)
                    .ConfigureAwait(false);
                if (callerScope is null)
                {
                    return;
                }

                // Aislamiento estricto por usuario/token en el alcance async de cada petición HTTP stateless
                using (McpCallerScopeAmbient.BeginScope(callerScope))
                {
                    await next().ConfigureAwait(false);
                }

                return;
            }

            StreamableHttpSecurityGate.ApplySecurityHeaders(context.Response);
            await next().ConfigureAwait(false);
        });

        OAuth21Endpoints.Map(app, oauthStore, profileStore, masterTokenStore, prefsStore);

        app.MapGet("/health", (HttpContext ctx, AppPreferencesStore store) =>
        {
            string host = ctx.Request.Host.Host;
            bool isLoopbackHost = string.Equals(host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "::1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "[::1]", StringComparison.OrdinalIgnoreCase);

            if (!isLoopbackHost || ctx.Request.Headers.ContainsKey("X-Forwarded-Host"))
            {
                return Results.NotFound();
            }

            AppPreferences prefs = store.Load();
            return Results.Json(new
            {
                status = "ok",
                service = MailBridgeMetadata.Slug,
                version = MailBridgeMetadata.Version,
                transport = "streamable-http",
                oauth21 = true,
                aiAccessPaused = prefs.IsAiAccessPaused,
            });
        });

        app.MapMcp("/mcp");

        await app.RunAsync().ConfigureAwait(false);
    }
}
