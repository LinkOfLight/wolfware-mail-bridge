# Copilot & Coding Assistant Instructions — WolfWare Mail Bridge

Read [`.ai/context.md`](../.ai/context.md) and [`docs/ARCHITECTURE.md`](../docs/ARCHITECTURE.md) for the complete architecture, packaging, and test reference.

## Key Rules for Every Edit
- **Build cleanliness:** Target `.NET 11` / C# 15 (`WindowsAppSDK 2.7.2` for `App`). All projects build with `TreatWarningsAsErrors=true`, `Nullable=enable`, and `AnalysisLevel=latest-recommended`. Do not introduce `#pragma warning disable`, `<NoWarn>`, or empty `catch {}` blocks.
- **Project boundaries:** `WolfWare.MailBridge.Core` must not reference `Microsoft.WindowsAppSDK` or `ModelContextProtocol`. `WolfWare.MailBridge.McpServer` must never write non-JSON-RPC bytes to `stdout`.
- **Security fail-closed:** Store credentials only via Windows DPAPI (`CurrentUser`), keep strict TLS (`CheckCertificateRevocation = true`), keep anti-XXE / anti-SSRF / `AttachmentPathGuard` / `LogScrubber` intact, and never add a local email cache database (inbox/drafts remain 100% in-memory).
- **Native WinUI 3 UI:** Zero WebView/HTML/CSS UI. Use Fluent Design 2 controls (`MicaBackdrop`, `SettingsCard`, `SettingsExpander`, `InfoBar`, `ContentDialog`), maintain Light / Dark / High Contrast support, keyboard navigation, and `AutomationProperties`.
- **Localization & copy:** Add every new UI/error string to both `src/WolfWare.MailBridge.Core/Localization/BridgeResources.resx` (EN) and `BridgeResources.es.resx` (ES) in clear, non-technical business language. Keep all code, tests, and docs 100% provider-agnostic (RFC 2606 domains only in tests).
- **Tests:** Add deterministic offline xUnit v3 tests in `tests/WolfWare.MailBridge.Tests` passing `TestContext.Current.CancellationToken` to async APIs.
