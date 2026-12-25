using System.Net;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.McpServer;

internal sealed record OAuthAuthorizeViewRequest(
    string ClientId,
    string RedirectUri,
    string CodeChallenge,
    string State,
    string Scope,
    string Resource);

internal static class OAuth21AuthorizePage
{
    public const string Stylesheet = """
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

    public static string RenderHtml(OAuthAuthorizeViewRequest req, string csrfToken, string? errorBanner)
    {
        ArgumentNullException.ThrowIfNull(req);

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
}
