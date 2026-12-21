# WolfWare Mail Bridge — Public Engineering & AI Assistant Context

This file provides concise, structured technical context for contributors and coding assistants working on **WolfWare Mail Bridge** (`wolfware-mail-bridge`).

> Full technical reference: [`docs/ARCHITECTURE.md`](../docs/ARCHITECTURE.md) · Contribution guidelines: [`CONTRIBUTING.md`](../CONTRIBUTING.md)

---

## 1. Tech Stack & Target Platform
- **Language / Runtime:** C# 15 on `.NET 11` (`global.json`, centralized NuGet versions in `Directory.Packages.props`).
- **Desktop UI:** **WinUI 3 / Windows App SDK 2.7.2** (`net11.0-windows10.0.26100.0`, min `10.0.19041.0`) + `CommunityToolkit.Mvvm` + `CommunityToolkit.WinUI.Controls.SettingsControls`.
- **Mail Engine:** **MailKit 5.x / MimeKit** (pure IMAP/SMTP, zero local email database).
- **MCP Server:** Official C# **`ModelContextProtocol` 2.5.x** over `stdio` (22 tools).
- **Testing:** **xUnit v3** (`net11.0`, Microsoft Testing Platform runner, deterministic offline mocks, 125+ tests).
- **Packaging:** MSIX-first Self-Contained (`win-x64`, `win-arm64`) + Portable ZIP sharing a single `.NET 11` runtime (`scripts/Stage-SharedMcpPayload.ps1`).
- **License:** `AGPL-3.0-only` ([`LICENSE`](../LICENSE)) + trademark/attribution notice ([`NOTICE`](../NOTICE)).

---

## 2. Solution Boundaries (Strict)
| Project | Path | Rules |
| :--- | :--- | :--- |
| `WolfWare.MailBridge.Core` | `src/WolfWare.MailBridge.Core` | Domain, DPAPI vault, Autodiscover v2, MailKit IMAP/SMTP, AI client config editors, localization `.resx`. **Must never reference WinUI 3 or ModelContextProtocol.** |
| `WolfWare.MailBridge.McpServer` | `src/WolfWare.MailBridge.McpServer` | Lightweight `stdio` MCP CLI (`22` tools). **0 non-JSON-RPC bytes on `stdout`**; all logs go to `stderr` via `ScrubbingConsoleFormatter`. |
| `WolfWare.MailBridge.App` | `src/WolfWare.MailBridge.App` | 100% native WinUI 3 Fluent Design 2 app, System Tray (`TrayIconController`), single-instance `Program.cs`, MSIX `StartupTask`. **Zero WebView / HTML / CSS UI.** |
| `WolfWare.MailBridge.Tests` | `tests/WolfWare.MailBridge.Tests` | Offline deterministic xUnit v3 tests (no real external network calls). |

---

## 3. Non-Negotiable Security & Quality Invariants
1. **Zero Warnings:** Solution builds with `TreatWarningsAsErrors=true`, `Nullable=enable`, and `AnalysisLevel=latest-recommended`. Never add `#pragma warning disable`, `<NoWarn>`, or empty `catch {}` blocks.
2. **Credentials & Privacy:**
   - Passwords are encrypted exclusively via Windows DPAPI (`ProtectedData`, `DataProtectionScope.CurrentUser` + per-account entropy) under `%LOCALAPPDATA%\WolfWare\MailBridge\` with user-only NTFS ACLs (`WindowsAclGuard`).
   - Never persist or log plaintext passwords, never expose them to MCP tools/LLMs, and keep `LogScrubber` covering all error paths.
   - Keep mailbox browsing and draft review **100% in-memory (0 MB local mail cache / zero SQLite)**.
3. **Fail-Closed Networking & Files:**
   - Enforce strict TLS (`CheckCertificateRevocation = true`; never use `SecureSocketOptions.None`, `StartTlsWhenAvailable`, or custom certificate-bypass callbacks).
   - XML parsers (`AutoconfigXmlParser`, `OutlookAutodiscoverXmlParser`) must keep `DtdProcessing.Prohibit` and `XmlResolver = null` (anti-XXE).
   - Autodiscover HTTP requests must enforce public HTTPS hosts and public-IP validation in `ConnectCallback` (anti-SSRF).
   - File operations must go through `AttachmentPathGuard` (anti-path-traversal, symlink checks, UNC/ADS/sensitive-path blocks) and `AtomicFileStorage` + `NamedMutexGuard`.
   - External URLs launched via `Launcher.LaunchUriAsync` must validate `https://`.
4. **MCP Safety:**
   - Never allow model-supplied parameters to bypass Supervised Mode confirmation (`PermissionGuard`).
   - Always frame untrusted external email content with per-invocation cryptographic boundaries (`[BOUNDARY:<nonce>]`).
5. **Native WinUI 3 & Brand Identity:**
   - Keep UI 100% native Fluent Design 2 (`MicaBackdrop Kind="BaseAlt"` / `Mica` / `DesktopAcrylicBackdrop`, `TitleBarHeightOption.Tall`, `NavigationView`, `SettingsCard`/`SettingsExpander`, `ThemeResource`).
   - Support Light, Dark, and High Contrast (`HighContrast`) themes, full keyboard navigation, and `AutomationProperties`.
   - Never alter the 6 Ahri polygons in `assets/brand/` or introduce forbidden palette colors checked by `BrandKitAndArchitectureTests`.
   - `Assets/AppIcon.ico` must preserve native 32-bit DIB BMP frames for 16..128 px (plus 256 px PNG) for Windows Shell / System Tray compatibility.
6. **Localization & Provider-Agnostic Copy:**
   - Every user-facing string must exist in **both** `BridgeResources.resx` (English fallback) and `BridgeResources.es.resx` (Spanish), written in clear non-technical language (no raw exceptions or internal codes shown to users).
   - Never hardcode real client domains, private servers, or provider-specific accounts in code, tests, or docs (use RFC 2606 domains such as `example.com`, `example.org`, `example.net`).

---

## 4. Build, Test & Verification Commands
```powershell
# Release build (0 warnings enforced)
dotnet build WolfWare.MailBridge.sln -c Release -p:Platform=x64

# Run full offline xUnit v3 test suite
dotnet test tests/WolfWare.MailBridge.Tests/WolfWare.MailBridge.Tests.csproj -c Release

# Security & deprecation audit
dotnet package list --vulnerable --include-transitive
dotnet package list --deprecated
```

## 5. Conventions for Pull Requests
- Use **Conventional Commits** (`feat:`, `fix:`, `refactor:`, `perf:`, `test:`, `docs:`, `ci:`, `chore:`).
- Update `CHANGELOG.md` under `## [Unreleased]` for user-visible changes.
- Add deterministic unit/integration tests in `tests/WolfWare.MailBridge.Tests` for every behavioral or security change, passing `TestContext.Current.CancellationToken` to async calls (`xUnit1051`).
