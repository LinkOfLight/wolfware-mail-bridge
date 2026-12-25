using System.Net;
using Microsoft.AspNetCore.Http;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;
using WolfWare.MailBridge.McpServer.Tools;

namespace WolfWare.MailBridge.McpServer;

internal static class StreamableHttpSecurityGate
{
    private static readonly HashSet<string> AllowedBrowserOrigins = new(StringComparer.OrdinalIgnoreCase)
    {
        "https://chatgpt.com",
        "https://chat.openai.com",
        "https://claude.ai",
    };

    public static bool IsOriginAllowed(string? originHeader)
    {
        if (string.IsNullOrWhiteSpace(originHeader))
        {
            // Llamadas servidor-a-servidor (OpenAI, Anthropic, túneles salientes, CLI) no envían Origin.
            return true;
        }

        string trimmed = originHeader.Trim();
        if (AllowedBrowserOrigins.Contains(trimmed))
        {
            return true;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        if (uri.Scheme is not ("http" or "https"))
        {
            return false;
        }

        string host = uri.DnsSafeHost;
        return string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, "::1", StringComparison.OrdinalIgnoreCase);
    }

    public static string? ExtractBearerToken(string? authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader))
        {
            return null;
        }

        const string prefix = "Bearer ";
        string trimmed = authorizationHeader.Trim();
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string token = trimmed[prefix.Length..].Trim();
        return string.IsNullOrWhiteSpace(token) ? null : token;
    }

    public static async Task<McpCallerScope?> ValidateMcpRequestAsync(
        HttpContext context,
        WebMcpTokenStore masterTokenStore,
        WebMcpClientProfileStore profileStore,
        OAuth21SessionStore oauthStore,
        AppPreferencesStore preferencesStore)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(masterTokenStore);
        ArgumentNullException.ThrowIfNull(profileStore);
        ArgumentNullException.ThrowIfNull(oauthStore);
        ArgumentNullException.ThrowIfNull(preferencesStore);

        ApplySecurityHeaders(context.Response);

        string? origin = context.Request.Headers.Origin.FirstOrDefault();
        if (!IsOriginAllowed(origin))
        {
            context.Response.StatusCode = (int)HttpStatusCode.Forbidden;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(McpJson.Serialize(new
            {
                ok = false,
                error = AppLocalization.Get("WebMcp_OriginRejected"),
            }), context.RequestAborted).ConfigureAwait(false);
            return null;
        }

        string? bearerToken = ExtractBearerToken(context.Request.Headers.Authorization.FirstOrDefault());
        WebMcpResolvedCaller? caller = oauthStore.ResolveAccessToken(bearerToken, profileStore)
            ?? profileStore.ResolveByAccessCode(bearerToken, masterTokenStore);

        if (caller is null)
        {
            string baseUrl = OAuth21Endpoints.ResolvePublicBaseUrl(context, preferencesStore);
            context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
            context.Response.Headers.WWWAuthenticate =
                $"Bearer resource_metadata=\"{baseUrl}/.well-known/oauth-protected-resource\", scope=\"mcp:mail\"";
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(McpJson.Serialize(new
            {
                ok = false,
                error = AppLocalization.Get("WebMcp_Unauthorized"),
            }), context.RequestAborted).ConfigureAwait(false);
            return null;
        }

        if (preferencesStore.LoadStrict().IsAiAccessPaused)
        {
            context.Response.StatusCode = (int)HttpStatusCode.Forbidden;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(McpJson.Serialize(new
            {
                ok = false,
                error = AppLocalization.Get("Perm_AiAccessGloballyPaused"),
            }), context.RequestAborted).ConfigureAwait(false);
            return null;
        }

        return caller.ToCallerScope();
    }

    public static void ApplySecurityHeaders(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers.CacheControl = "private, no-store";
        response.Headers["X-Content-Type-Options"] = "nosniff";
        response.Headers["Referrer-Policy"] = "no-referrer";
    }
}
