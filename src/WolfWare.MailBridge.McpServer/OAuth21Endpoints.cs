using System.Net;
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

    private const string OAuthStylesheet = """
        :root { color-scheme: light dark; }
        * { box-sizing: border-box; }
        body {
          margin: 0; min-height: 100vh; display: grid; place-items: center; padding: 24px;
          font-family: "Segoe UI Variable", "Segoe UI", system-ui, sans-serif;
          background: #F4F7F9; color: #0F1722;
        }
        @media (prefers-color-scheme: dark) {
          body { background: #0B0F17; color: #F8FAFC; }
          .card { background: #141B26; border-color: #263143; }
          .muted { color: #94A3B8; }
          input[type="password"] { background: #0B0F17; color: #F8FAFC; border-color: #263143; }
          button { background: #34D399; color: #0B0F17; }
          button:hover { background: #22B982; }
        }
        .card {
          width: 100%; max-width: 440px; padding: 28px; border-radius: 12px;
          background: #FFFFFF; border: 1px solid #D6DCE5;
        }
        .brand { font-size: 14px; font-weight: 700; letter-spacing: .02em; margin-bottom: 12px; color: #0A6847; }
        @media (prefers-color-scheme: dark) { .brand { color: #34D399; } }
        h1 { margin: 0 0 8px; font-size: 20px; line-height: 1.3; }
        p { margin: 0 0 16px; font-size: 14px; line-height: 1.5; }
        .muted { color: #475569; }
        label { display: block; font-size: 13px; font-weight: 600; margin-bottom: 6px; }
        input[type="password"] {
          width: 100%; padding: 10px 12px; border-radius: 6px; border: 1px solid #CBD5E1;
          font-family: Consolas, monospace; font-size: 14px; margin-bottom: 16px;
        }
        button {
          width: 100%; padding: 11px 16px; border: 0; border-radius: 6px; font-size: 14px;
          font-weight: 600; cursor: pointer; background: #0A6847; color: #FFFFFF;
        }
        button:hover { background: #075037; }
        .error {
          padding: 10px 12px; border-radius: 6px; margin-bottom: 14px; font-size: 13px;
          background: #FEE2E2; color: #991B1B; border: 1px solid #FCA5A5;
        }
        @media (prefers-color-scheme: dark) {
          .error { background: #3B1219; color: #FCA5A5; border-color: #7F1D1D; }
        }
        .meta { margin-top: 14px; font-size: 12px; }
        """;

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
            return Results.Text(OAuthStylesheet, "text/css; charset=utf-8");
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
                    grant_types = new[] { "authorization_code", "refresh_token" },
                    response_types = new[] { "code" },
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
            if (!TryReadAuthorizeParams(ctx.Request.Query, oauthStore, out AuthorizeRequestParams req, out string? errorMsg))
            {
                return Results.BadRequest(new { error = "invalid_request", error_description = errorMsg });
            }

            string csrf = oauthStore.IssueCsrfToken();
            SetCsrfCookie(ctx, csrf, preferencesStore);
            string html = BuildAuthorizeHtml(req, csrf, errorBanner: null);
            return Results.Text(html, "text/html; charset=utf-8");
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
            if (!TryReadAuthorizeParams(form, oauthStore, out AuthorizeRequestParams req, out string? errorMsg))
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
                    BuildAuthorizeHtml(req, freshCsrf, AppLocalization.Get("WebMcp_OAuthCsrfError")),
                    "text/html; charset=utf-8",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            if (preferencesStore.Load().IsAiAccessPaused)
            {
                string freshCsrf = oauthStore.IssueCsrfToken();
                SetCsrfCookie(ctx, freshCsrf, preferencesStore);
                return Results.Text(
                    BuildAuthorizeHtml(req, freshCsrf, AppLocalization.Get("Perm_AiAccessGloballyPaused")),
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
                    BuildAuthorizeHtml(req, freshCsrf, AppLocalization.Get("WebMcp_OAuthInvalidCode")),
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

            OAuthIssuedTokens? issued = null;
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
            scopes_supported = new[] { "mcp:mail" },
            bearer_methods_supported = new[] { "header" },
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
            scopes_supported = new[] { "mcp:mail" },
            response_types_supported = new[] { "code" },
            grant_types_supported = new[] { "authorization_code", "refresh_token" },
            token_endpoint_auth_methods_supported = new[] { "none" },
            code_challenge_methods_supported = new[] { "S256" },
        });
    }

    private static bool TryReadAuthorizeParams(
        IEnumerable<KeyValuePair<string, Microsoft.Extensions.Primitives.StringValues>> source,
        OAuth21SessionStore oauthStore,
        out AuthorizeRequestParams parsed,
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

        parsed = new AuthorizeRequestParams(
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

    private static string BuildAuthorizeHtml(AuthorizeRequestParams req, string csrfToken, string? errorBanner)
    {
        string title = WebUtility.HtmlEncode(AppLocalization.Get("WebMcp_OAuthPageTitle"));
        string subtitle = WebUtility.HtmlEncode(AppLocalization.Get("WebMcp_OAuthPageSubtitle"));
        string codeLabel = WebUtility.HtmlEncode(AppLocalization.Get("WebMcp_OAuthCodeLabel"));
        string submitLabel = WebUtility.HtmlEncode(AppLocalization.Get("WebMcp_OAuthSubmitBtn"));
        string footerNote = WebUtility.HtmlEncode(AppLocalization.Get("WebMcp_OAuthFooterNote"));
        string errorHtml = string.IsNullOrWhiteSpace(errorBanner)
            ? string.Empty
            : $"<div class=\"error\">{WebUtility.HtmlEncode(errorBanner)}</div>";

        return $"""
            <!DOCTYPE html>
            <html lang="{(AppLocalization.CurrentLanguage == AppLanguage.Spanish ? "es" : "en")}">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <title>{title} — WolfWare Mail Bridge</title>
              <link rel="stylesheet" href="/oauth/style.css" />
            </head>
            <body>
              <main class="card">
                <div class="brand">WolfWare · Mail Bridge</div>
                <h1>{title}</h1>
                <p class="muted">{subtitle}</p>
                {errorHtml}
                <form method="post" action="/oauth/authorize" autocomplete="off">
                  <input type="hidden" name="response_type" value="code" />
                  <input type="hidden" name="client_id" value="{WebUtility.HtmlEncode(req.ClientId)}" />
                  <input type="hidden" name="redirect_uri" value="{WebUtility.HtmlEncode(req.RedirectUri)}" />
                  <input type="hidden" name="code_challenge" value="{WebUtility.HtmlEncode(req.CodeChallenge)}" />
                  <input type="hidden" name="code_challenge_method" value="S256" />
                  <input type="hidden" name="state" value="{WebUtility.HtmlEncode(req.State)}" />
                  <input type="hidden" name="scope" value="{WebUtility.HtmlEncode(req.Scope)}" />
                  <input type="hidden" name="resource" value="{WebUtility.HtmlEncode(req.Resource)}" />
                  <input type="hidden" name="csrf_token" value="{WebUtility.HtmlEncode(csrfToken)}" />
                  <label for="access_code">{codeLabel}</label>
                  <input id="access_code" name="access_code" type="password" required="required" placeholder="wwmb_u_..." />
                  <button type="submit">{submitLabel}</button>
                </form>
                <p class="muted meta">{footerNote}</p>
              </main>
            </body>
            </html>
            """;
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

    private sealed record AuthorizeRequestParams(
        string ClientId,
        string RedirectUri,
        string CodeChallenge,
        string State,
        string Scope,
        string Resource);
}
