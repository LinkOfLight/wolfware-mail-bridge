using System.Globalization;
using System.Text.Json;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.AiClients;

public static class WebMcpCommandBuilder
{
    private static readonly JsonSerializerOptions IndentedJsonOptions = new()
    {
        WriteIndented = true,
    };

    public static string BuildLocalEndpointUrl(int port)
    {
        int normalized = AppPreferencesStore.NormalizeWebMcpPort(port);
        return string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{normalized}/mcp");
    }

    public static string BuildPublicMcpUrl(string? publicBaseUrl, int fallbackPort)
    {
        if (!string.IsNullOrWhiteSpace(publicBaseUrl)
            && Uri.TryCreate(publicBaseUrl.Trim(), UriKind.Absolute, out Uri? uri)
            && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return $"{uri.GetLeftPart(UriPartial.Authority).TrimEnd('/')}/mcp";
        }

        return BuildLocalEndpointUrl(fallbackPort);
    }

    public static string BuildHealthEndpointUrl(int port)
    {
        int normalized = AppPreferencesStore.NormalizeWebMcpPort(port);
        return string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{normalized}/health");
    }

    public static string BuildBearerHeader(string bearerToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bearerToken);
        return $"Authorization: Bearer {bearerToken.Trim()}";
    }

    public static string BuildOpenAiTunnelCommand(int port) =>
        $"tunnel-client --tunnel-id <YOUR_TUNNEL_ID> --target {BuildLocalEndpointUrl(port)}";

    public static string BuildCloudflareTunnelCommand(int port)
    {
        int normalized = AppPreferencesStore.NormalizeWebMcpPort(port);
        return string.Create(CultureInfo.InvariantCulture, $"cloudflared tunnel --url http://127.0.0.1:{normalized}");
    }

    public static string BuildStreamableHttpJsonSnippet(int port, string bearerToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bearerToken);

        var payload = new
        {
            mcpServers = new Dictionary<string, object>
            {
                [AiClientRegistry.ServerKey] = new
                {
                    url = BuildLocalEndpointUrl(port),
                    headers = new Dictionary<string, string>
                    {
                        ["Authorization"] = $"Bearer {bearerToken.Trim()}",
                    },
                },
            },
        };

        return JsonSerializer.Serialize(payload, IndentedJsonOptions);
    }
}
