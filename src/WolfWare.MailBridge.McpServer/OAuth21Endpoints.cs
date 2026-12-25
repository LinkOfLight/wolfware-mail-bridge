using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using WolfWare.MailBridge.Core;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.McpServer;

internal static class OAuth21Endpoints
{
    private const string CsrfCookieName = "wwmb_oauth_csrf";
    private static readonly string[] ScopesSupported = ["mcp:mail"];
    private static readonly string[] BearerMethodsSupported = ["header"];
    private static readonly string[] ResponseTypesSupported = ["code"];
    private static readonly string[] GrantTypesSupported = ["authorization_code", "refresh_token"];
    private static readonly string[] TokenEndpointAuthMethodsSupported = ["none"];
    private static readonly string[] CodeChallengeMethodsSupported = ["S256"];

    public static void Map(
        WebApplication app,
        OAuth21SessionStore oauthStore,
        WebMcpClientProfileStore profileStore,
        WebMcpTokenStore masterTokenStore,
        AppPreferencesStore preferencesStore)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(oauthStore);
        ArgumentNullException.ThrowIfNull(profileStore);
        ArgumentNullException.ThrowIfNull(masterTokenStore);
        ArgumentNullException.ThrowIfNull(preferencesStore);

        // RFC 9728 — Protected Resource Metadata (raíz y variante específica de /mcp)
        app.MapGet("/.well-known/oauth-protected-resource", (HttpContext ctx) => BuildProtectedResourceMetadata(ctx, preferencesStore));
        app.MapGet("/.well-known/oauth-protected-resource/mcp", (HttpContext ctx) => BuildProtectedResourceMetadata(ctx, preferencesStore));

        // RFC 8414 — Authorization Server Metadata (+ alias OIDC discovery)
        app.MapGet("/.well-known/oauth-authorization-server", (HttpContext ctx) => BuildAuthServerMetadata(ctx, preferencesStore));
        app.MapGet("/.well-known/openid-configuration", (HttpContext ctx) => BuildAuthServerMetadata(ctx, preferencesStore));

        // Hoja de estilos CSP-safe para la página de autorización (cero <style> inline)
        app.MapGet("/oauth/style.css", (HttpContext ctx) =>
        {
            StreamableHttpSecurityGate.ApplySecurityHeaders(ctx.Response);
            return Results.Text(OAuth21AuthorizePage.Stylesheet, "text/css; charset=utf-8");
        });

        // RFC 7591 — Dynamic Client Registration (ChatGPT Web/Móvil y Claude.ai Web/Móvil)
        app.MapPost("/oauth/register", async (HttpContext ctx) =>
        {
            StreamableHttpSecurityGate.ApplySecurityHeaders(ctx.Response);
            try
            {
                using JsonDocument doc = await JsonDocument.ParseAsync(ctx.Request.Body, cancellationToken: ctx.RequestAborted).ConfigureAwait(false);
                JsonElement root = doc.RootElement;
                string? clientName = root.TryGetProperty("client_name", out JsonElement nameEl) && nameEl.ValueKind == JsonValueKind.String
                    ? nameEl.GetString()
                    : null;

                List<string> redirects = [];
                if (root.TryGetProperty("redirect_uris", out JsonElement urisEl) && urisEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement item in urisEl.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String && item.GetString() is string uri)
                        {
                            redirects.Add(uri);
                        }
                    }
                }

                OAuthRegisteredClient registered = oauthStore.RegisterClient(clientName, redirects);
                return Results.Json(new
                {
                    client_id = registered.ClientId,
                    client_name = registered.ClientName,
                    redirect_uris = registered.RedirectUris,
                    grant_types = GrantTypesSupported,
                    response_types = ResponseTypesSupported,
                    token_endpoint_auth_method = "none",
                }, statusCode: StatusCodes.Status201Created);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException)
            {
                return Results.Json(
                    new { error = "invalid_client_metadata", error_description = ex.Message },
                    statusCode: StatusCodes.Status400BadRequest);
            }
        });

        // OAuth 2.1 Authorization Endpoint (GET: formulario de código personal de acceso)
        app.MapGet("/oauth/authorize", (HttpContext ctx) =>
        {
            ApplyOAuthPageHeaders(ctx.Response);
            if (!TryReadAuthorizeParams(ctx.Request.Query, oauthStore, out OAuthAuthorizeViewRequest req, out string? errorMsg))
            {
                return Results.BadRequest(new { error = "invalid_request", error_description = errorMsg });
            }

            string csrf = oauthStore.IssueCsrfToken();
            SetCsrfCookie(ctx, csrf, preferencesStore);
            return Results.Text(OAuth21AuthorizePage.RenderHtml(req, csrf, errorBanner: null), "text/html; charset=utf-8");
        });

        // OAuth 2.1 Authorization Endpoint (POST: valida código personal + emite auth code PKCE)
        app.MapPost("/oauth/authorize", async (HttpContext ctx) =>
        {
            ApplyOAuthPageHeaders(ctx.Response);
            if (!ctx.Request.HasFormContentType)
            {
                return Results.BadRequest(new { error = "invalid_request" });
            }

            IFormCollection form = await ctx.Request.ReadFormAsync(ctx.RequestAborted).ConfigureAwait(false);
            if (!TryReadAuthorizeParams(form, oauthStore, out OAuthAuthorizeViewRequest req, out string? errorMsg))
            {
                return Results.BadRequest(new { error = "invalid_request", error_description = errorMsg });
            }

            string? cookieCsrf = ctx.Request.Cookies[CsrfCookieName];
            string? formCsrf = form["csrf_token"].FirstOrDefault();
            if (!oauthStore.ConsumeCsrfToken(cookieCsrf, formCsrf))
            {
                string freshCsrf = oauthStore.IssueCsrfToken();
                SetCsrfCookie(ctx, freshCsrf, preferencesStore);
                return Results.Text(
                    OAuth21AuthorizePage.RenderHtml(req, freshCsrf, AppLocalization.Get("WebMcp_OAuthCsrfError")),
                    "text/html; charset=utf-8",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            if (preferencesStore.LoadStrict().IsAiAccessPaused)
            {
                string freshCsrf = oauthStore.IssueCsrfToken();
                SetCsrfCookie(ctx, freshCsrf, preferencesStore);
                return Results.Text(
                    OAuth21AuthorizePage.RenderHtml(req, freshCsrf, AppLocalization.Get("Perm_AiAccessGloballyPaused")),
                    "text/html; charset=utf-8",
                    statusCode: StatusCodes.Status403Forbidden);
            }

            string? accessCode = form["access_code"].FirstOrDefault();
            WebMcpResolvedCaller? caller = profileStore.ResolveByAccessCode(accessCode, masterTokenStore);
            if (caller is null)
            {
                string freshCsrf = oauthStore.IssueCsrfToken();
                SetCsrfCookie(ctx, freshCsrf, preferencesStore);
                return Results.Text(
                    OAuth21AuthorizePage.RenderHtml(req, freshCsrf, AppLocalization.Get("WebMcp_OAuthInvalidCode")),
                    "text/html; charset=utf-8",
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            string authCode = oauthStore.CreateAuthorizationCode(
                req.ClientId,
                req.RedirectUri,
                req.CodeChallenge,
                req.Resource,
                caller);

            string separator = req.RedirectUri.Contains('?', StringComparison.Ordinal) ? "&" : "?";
            StringBuilder redirect = new(req.RedirectUri);
            redirect.Append(separator);
            redirect.Append("code=");
            redirect.Append(Uri.EscapeDataString(authCode));
            if (!string.IsNullOrEmpty(req.State))
            {
                redirect.Append("&state=");
                redirect.Append(Uri.EscapeDataString(req.State));
            }

            return Results.Redirect(redirect.ToString());
        });

        // OAuth 2.1 Token Endpoint (authorization_code + PKCE S256 y refresh_token)
        app.MapPost("/oauth/token", async (HttpContext ctx) =>
        {
            StreamableHttpSecurityGate.ApplySecurityHeaders(ctx.Response);
            Dictionary<string, string> fields = await ReadTokenRequestFieldsAsync(ctx).ConfigureAwait(false);
            fields.TryGetValue("grant_type", out string? grantType);
            fields.TryGetValue("client_id", out string? clientId);

            OAuthIssuedTokens? issued;
            if (string.Equals(grantType, "authorization_code", StringComparison.Ordinal))
            {
                fields.TryGetValue("code", out string? code);
                fields.TryGetValue("redirect_uri", out string? redirectUri);
                fields.TryGetValue("code_verifier", out string? codeVerifier);
                issued = oauthStore.ExchangeAuthorizationCode(code, clientId, redirectUri, codeVerifier);
            }
            else if (string.Equals(grantType, "refresh_token", StringComparison.Ordinal))
            {
                fields.TryGetValue("refresh_token", out string? refreshToken);
                issued = oauthStore.RefreshAccessToken(refreshToken, clientId, profileStore);
            }
            else
            {
                return Results.Json(new { error = "unsupported_grant_type" }, statusCode: StatusCodes.Status400BadRequest);
            }

            if (issued is null)
            {
                return Results.Json(new { error = "invalid_grant" }, statusCode: StatusCodes.Status400BadRequest);
            }

            return Results.Json(new
            {
                access_token = issued.AccessToken,
                token_type = "Bearer",
                expires_in = issued.ExpiresInSeconds,
                refresh_token = issued.RefreshToken,
                scope = issued.Scope,
            });
        });
    }

    public static string ResolvePublicBaseUrl(HttpContext context, AppPreferencesStore preferencesStore)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(preferencesStore);

        string? configured = preferencesStore.Load().WebMcpPublicBaseUrl;
        if (TryNormalizePublicHttpsBaseUrl(configured, out string? normalizedConfigured))
        {
            return normalizedConfigured!;
        }

        string? fwdProto = context.Request.Headers["X-Forwarded-Proto"].FirstOrDefault()?.Trim();
        string? fwdHost = context.Request.Headers["X-Forwarded-Host"].FirstOrDefault()?.Trim();
        if (string.Equals(fwdProto, "https", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(fwdHost)
            && Uri.TryCreate($"https://{fwdHost}", UriKind.Absolute, out Uri? fwdUri)
            && string.Equals(fwdUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return fwdUri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
        }

        return $"{context.Request.Scheme}://{context.Request.Host}".TrimEnd('/');
    }

    public static bool TryNormalizePublicHttpsBaseUrl(string? raw, out string? normalized)
    {
        normalized = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out Uri? uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || string.IsNullOrWhiteSpace(uri.Host))
        {
            return false;
        }

        normalized = uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
        return true;
    }

    private static IResult BuildProtectedResourceMetadata(HttpContext ctx, AppPreferencesStore preferencesStore)
    {
        StreamableHttpSecurityGate.ApplySecurityHeaders(ctx.Response);
        string baseUrl = ResolvePublicBaseUrl(ctx, preferencesStore);
        return Results.Json(new
        {
            resource = $"{baseUrl}/mcp",
            authorization_servers = new[] { baseUrl },
            scopes_supported = ScopesSupported,
            bearer_methods_supported = BearerMethodsSupported,
            resource_name = MailBridgeMetadata.ProductName,
        });
    }

    private static IResult BuildAuthServerMetadata(HttpContext ctx, AppPreferencesStore preferencesStore)
    {
        StreamableHttpSecurityGate.ApplySecurityHeaders(ctx.Response);
        string baseUrl = ResolvePublicBaseUrl(ctx, preferencesStore);
        return Results.Json(new
        {
            issuer = baseUrl,
            authorization_endpoint = $"{baseUrl}/oauth/authorize",
            token_endpoint = $"{baseUrl}/oauth/token",
            registration_endpoint = $"{baseUrl}/oauth/register",
            scopes_supported = ScopesSupported,
            response_types_supported = ResponseTypesSupported,
            grant_types_supported = GrantTypesSupported,
            token_endpoint_auth_methods_supported = TokenEndpointAuthMethodsSupported,
            code_challenge_methods_supported = CodeChallengeMethodsSupported,
        });
    }

    private static bool TryReadAuthorizeParams(
        IEnumerable<KeyValuePair<string, Microsoft.Extensions.Primitives.StringValues>> source,
        OAuth21SessionStore oauthStore,
        out OAuthAuthorizeViewRequest parsed,
        out string? error)
    {
        Dictionary<string, string> map = new(StringComparer.Ordinal);
        foreach ((string k, Microsoft.Extensions.Primitives.StringValues v) in source)
        {
            map[k] = v.FirstOrDefault() ?? string.Empty;
        }

        map.TryGetValue("response_type", out string? responseType);
        map.TryGetValue("client_id", out string? clientId);
        map.TryGetValue("redirect_uri", out string? redirectUri);
        map.TryGetValue("code_challenge", out string? codeChallenge);
        map.TryGetValue("code_challenge_method", out string? codeChallengeMethod);
        map.TryGetValue("state", out string? state);
        map.TryGetValue("scope", out string? scope);
        map.TryGetValue("resource", out string? resource);

        parsed = new OAuthAuthorizeViewRequest(
            clientId ?? string.Empty,
            redirectUri ?? string.Empty,
            codeChallenge ?? string.Empty,
            state ?? string.Empty,
            scope ?? "mcp:mail",
            resource ?? string.Empty);

        if (!string.Equals(responseType, "code", StringComparison.Ordinal))
        {
            error = "response_type must be code.";
            return false;
        }

        if (!oauthStore.ValidateClientRedirect(clientId, redirectUri))
        {
            error = "Invalid client_id or redirect_uri.";
            return false;
        }

        if (!string.Equals(codeChallengeMethod, "S256", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(codeChallenge)
            || codeChallenge.Length is < 32 or > 128)
        {
            error = "PKCE S256 code_challenge is required.";
            return false;
        }

        error = null;
        return true;
    }

    private static void ApplyOAuthPageHeaders(HttpResponse response)
    {
        StreamableHttpSecurityGate.ApplySecurityHeaders(response);
        response.Headers.ContentSecurityPolicy =
            "default-src 'none'; style-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'";
    }

    private static void SetCsrfCookie(HttpContext ctx, string csrfToken, AppPreferencesStore preferencesStore)
    {
        bool isHttps = ResolvePublicBaseUrl(ctx, preferencesStore).StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        ctx.Response.Cookies.Append(CsrfCookieName, csrfToken, new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Secure = isHttps,
            Path = "/oauth/authorize",
            MaxAge = TimeSpan.FromMinutes(15),
        });
    }

    private static async Task<Dictionary<string, string>> ReadTokenRequestFieldsAsync(HttpContext ctx)
    {
        Dictionary<string, string> fields = new(StringComparer.Ordinal);
        if (ctx.Request.HasFormContentType)
        {
            IFormCollection form = await ctx.Request.ReadFormAsync(ctx.RequestAborted).ConfigureAwait(false);
            foreach ((string key, Microsoft.Extensions.Primitives.StringValues val) in form)
            {
                fields[key] = val.FirstOrDefault() ?? string.Empty;
            }

            return fields;
        }

        try
        {
            using JsonDocument doc = await JsonDocument.ParseAsync(ctx.Request.Body, cancellationToken: ctx.RequestAborted).ConfigureAwait(false);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.String && prop.Value.GetString() is string s)
                    {
                        fields[prop.Name] = s;
                    }
                }
            }
        }
        catch (JsonException ex)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }

        return fields;
    }
}
