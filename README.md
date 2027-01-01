<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="./assets/brand/wolfware-mail-bridge-horizontal-1line-obsidian.svg">
    <source media="(prefers-color-scheme: light)" srcset="./assets/brand/wolfware-mail-bridge-horizontal-1line-light.svg">
    <img alt="WolfWare Mail Bridge" src="./assets/brand/wolfware-mail-bridge-horizontal-1line-light.svg" height="64">
  </picture>
</p>

<p align="center">
  <strong>Native Windows 11 (WinUI 3) desktop app &amp; local multi-account IMAP/SMTP MCP server — 24 tools, Windows DPAPI encryption, 0 MB disk cache, OAuth 2.1 multi-user bridge &amp; 100% provider-agnostic.</strong><br/>
  <em>Aplicación nativa de escritorio para Windows 11 (WinUI 3) y servidor MCP local de correo IMAP/SMTP multicuenta con 24 herramientas, cifrado DPAPI, 0 MB de caché en disco y bilingüe automático (ES / EN).</em>
</p>

<p align="center">
  <a href="https://github.com/LinkOfLight/wolfware-mail-bridge/actions/workflows/ci.yml">
    <img src="https://github.com/LinkOfLight/wolfware-mail-bridge/actions/workflows/ci.yml/badge.svg" alt="WolfWare CI">
  </a>
  <img src="https://img.shields.io/badge/WolfWare-Technology-0B0F17?labelColor=0A6847" alt="WolfWare Technology">
  <img src="https://img.shields.io/badge/MCP-24_Tools_%C2%B7_C%23_SDK_2.5-0A6847?labelColor=0B0F17" alt="24 MCP Tools · C# SDK 2.5">
  <img src="https://img.shields.io/badge/Windows_11-.NET_11_%2F_WinUI_3-0B0F17?labelColor=141B26" alt="Windows 11 · .NET 11 / WinUI 3">
  <img src="https://img.shields.io/badge/i18n-ES_%2F_EN_auto-0A6847?labelColor=141B26" alt="ES / EN automatic">
  <img src="https://img.shields.io/badge/License-AGPL--3.0--only-0B0F17?labelColor=141B26" alt="AGPL-3.0-only">
</p>

<p align="center">
  <strong>Visual User Guides / Guías visuales paso a paso:</strong>
  <a href="./docs/USER_GUIDE.md">English User Guide</a> ·
  <a href="./docs/GUIA_USUARIO.md">Guía de Usuario en Español</a> ·
  <a href="https://github.com/LinkOfLight/wolfware-mail-bridge/releases">Download Releases (x64 &amp; ARM64)</a>
</p>

---

## How It Works / Cómo funciona

```mermaid
flowchart LR
  AI["AI Assistants / Asistentes de IA<br/>ChatGPT · Claude · Antigravity<br/>Cursor · VS Code · Windsurf"]
  BRIDGE["WolfWare Mail Bridge<br/>WinUI 3 + MCP Server (MSIX / Portable)<br/>DPAPI · Permissions · 0 MB disk cache"]
  MAIL["Any IMAP/SMTP Provider<br/>Cualquier Buzón IMAP/SMTP<br/>SSL/TLS · STARTTLS fail-closed"]

  AI <-->|"Local MCP stdio or Streamable HTTP<br/>(127.0.0.1 + OAuth 2.1 / Bearer · 0 passwords)"| BRIDGE
  BRIDGE <-->|"Strict TLS"| MAIL
```

## Key Features (English)

- **100% Provider-Agnostic Multi-Account IMAP/SMTP:** Connect any corporate, self-hosted, or personal mailbox via smart **Autodiscover v2** (DNS SRV RFC 6186, Microsoft/Outlook POX XML, Mozilla Autoconfig/ISPDB, TLS & `CNAME` probing, automatic port/TLS self-healing) or guided manual setup.
- **Zero-Password Exposure & Windows DPAPI:** Credentials stay encrypted strictly for your Windows user (`DataProtectionScope.CurrentUser` + per-account entropy + restricted NTFS ACLs). AI assistants never receive your password.
- **0 MB Local Email Cache (100% In-RAM Inbox & Drafts):** Browse folders, read emails, and review/edit/send AI-prepared drafts directly in RAM with zero SQLite databases or persistent mailbox copies on disk.
- **1-Click Setup for 7 Local AI Clients + Multi-User Web/Mobile OAuth 2.1:** Auto-configures (with `.bak` backups) **ChatGPT Desktop / Codex**, **Google Antigravity**, **Claude Desktop**, **Claude Code**, **Cursor**, **VS Code**, and **Windsurf**, plus an opt-in **Streamable HTTP + native OAuth 2.1 (PKCE `S256`, RFC 9728/8414/7591)** bridge for `chatgpt.com`, `claude.ai`, and mobile apps with strict per-user mailbox isolation.
- **24 Token-Efficient MCP Tools + In-RAM Attachment Reader:** Smart character budgets (`12 000` chars/email, `8 × 4 000` chars/thread), **`read_attachment`** in RAM (PDF, Word `.docx`, Excel `.xlsx`, text/CSV/JSON/HTML, and multimodal PNG/JPEG/WebP/GIF images without writing to disk), and header-only **`search_contacts`**.
- **Enterprise Guardrails & Instant Kill-Switch:** Global **Stop AI Access** button (in-app & System Tray), per-account permission presets (*Read-Only*, *Read & Drafts*, *Supervised Full Access*, *Full Autonomous Mode*), automatic **Spam/Junk** blocking + custom hidden folders, hourly autonomous send limits, mandatory draft review for outbound attachments, and always-on **anti-prompt injection** cryptographic boundaries.
- **Native Windows 11 Experience (Zero WebView):** Fluent Design 2 (`MicaBackdrop Kind="BaseAlt"`, `Mica`, `DesktopAcrylicBackdrop`, Light/Dark/High-Contrast), System Tray integration, MSIX `StartupTask`, self-contained `win-x64` / `win-arm64` packages, and automatic ES/EN localization.

---

## Quick Start & MCP Configuration

1. **Download:** Grab the latest self-contained `win-x64` (Intel/AMD) or `win-arm64` (Surface/Copilot+) **Portable ZIP** or **MSIX** from [GitHub Releases](https://github.com/LinkOfLight/wolfware-mail-bridge/releases) — no separate `.NET` runtime required.
2. **Add your mailbox:** Open **WolfWare Mail Bridge** → **My Accounts** → enter your email and password → **Detect & connect**.
3. **Connect your AI in 1 click:** Open **Connect Your AIs** and click **Connect** next to Claude, ChatGPT/Codex, Antigravity, Cursor, VS Code, or Windsurf.

For any custom MCP client (`stdio` transport, `0` non-JSON-RPC bytes on `stdout`):

```json
{
  "mcpServers": {
    "wolfware-mail-bridge": {
      "command": "wolfware-mail-bridge-mcp.exe",
      "args": []
    }
  }
}
```

*(With the Portable ZIP, point `"command"` to the full path of `WolfWare.MailBridge.McpServer.exe`. Optional `--account <id-or-email>` pins a client to a single mailbox; `--http --port 38421` starts the opt-in local Streamable HTTP + OAuth 2.1 bridge on `127.0.0.1`.)*

---

## 24 MCP Tools Reference

| Category | Tools | Highlights |
| :--- | :--- | :--- |
| **Accounts (2)** | `list_accounts`, `get_mailbox_stats` | Lists accounts, permissions, `autonomousMode` status, and live verifiable folder counts. |
| **Read, Search & Attachments (8)** | `list_folders`, `search_emails`, `get_email`, `get_thread`, `list_attachments`, `read_attachment`, `search_contacts`, `download_attachment` | Token-budgeted reading, cryptographic anti-prompt-injection delimiters, in-RAM PDF/DOCX/XLSX/image reading, header-only contact lookup, and safe anti-path-traversal downloads. |
| **Compose & Drafts (6)** | `create_draft`, `update_draft`, `delete_draft`, `send_email`, `reply_email`, `forward_email` | Full compose lifecycle respecting supervised draft confirmation, hourly autonomous rate limits, and optional safe outbound-attachment folder rules. |
| **Organize & Folders (8)** | `mark_emails`, `move_emails`, `copy_emails`, `create_folder`, `rename_folder`, `delete_folder`, `trash_emails`, `delete_emails_permanently` | Read/unread & flagged states, folder management (`SPECIAL-USE` protected), safe trash, and guarded permanent delete. |

---

## Características principales (Español)

- **Bilingüe automático en lenguaje de negocio (`ES` / fallback `EN`):** detecta el idioma principal de Windows (`es*` → castellano; cualquier otro idioma → inglés automáticamente), con selector en vivo sin reiniciar y **Guía visual** nativa integrada en la app.
- **Autodiscover v2 compatible con Outlook + fallback manual guiado:** DNS SRV (RFC 6186), **Microsoft / Outlook Autodiscover POX XML** (`_autodiscover._tcp` + redirecciones HTTPS seguras), Mozilla Autoconfig + ISPDB (dominio y raíz `MX`), sondeo TLS con resolución `CNAME`, respaldo automático ante XML obsoletos, autocuración de puertos (`465 SSL` ↔ `587 STARTTLS`) y detección de Webmail (`https://` obligatorio).
- **Recuento contrastable en vivo:** total del buzón y desglose exacto por carpetas (`Recibidos`, `Sin leer`, `Borradores`, `Enviados`, `Papelera`, `Spam` y personalizadas) + botón directo **«Abrir Webmail»**.
- **Bandeja y borradores 100 % en RAM (0 MB de caché en disco):** consulta carpetas, lee correos en texto limpio seguro, descarga adjuntos solo bajo petición y revisa/edita/envía borradores preparados por tu IA sin crear bases de datos locales.
- **Conexión en 1 clic con 7 IAs locales + acceso multiusuario web y móvil (`chatgpt.com`, `claude.ai` y apps móviles):** ChatGPT Desktop / Codex App y CLI, Google Antigravity, Claude Desktop, Claude Code, Cursor, VS Code y Windsurf (con copia `.bak`), más puente **opt-in Streamable HTTP + OAuth 2.1 nativo (PKCE `S256`, RFC 9728/8414/7591)** con **códigos personales por usuario/dispositivo y aislamiento estricto por buzón**.
- **24 herramientas MCP con ahorro de tokens y lectura en RAM de adjuntos:** lectura/búsqueda/hilos con presupuesto inteligente de caracteres (`12 000` por correo / `8 × 4 000` por hilo), **`read_attachment`** en memoria RAM (PDF, Word `.docx`, Excel `.xlsx`, texto/CSV/JSON/HTML e imágenes multimodales PNG/JPEG/WebP/GIF sin escribir en disco) y **`search_contacts`** rápido por cabeceras.
- **Controles de seguridad avanzados y botón de emergencia (*Kill-Switch*):** parada global instantánea desde la app o el icono del *System Tray*, bloqueo automático de la carpeta **Spam/Junk** + carpetas ocultas por cuenta, límite configurable de envíos autónomos por hora, revisión obligatoria en borrador al enviar adjuntos, carpeta segura opcional para adjuntos salientes y defensa **anti-*prompt injection*** siempre activa.
- **Área de notificación (iconos ocultos) y autoarranque silencioso MSIX:** minimizable junto al reloj de Windows con menú contextual nativo y `StartupTask` (`WolfWareMailBridgeStartup`, desactivable en 1 clic).
- **Instalación MSIX Self-Contained (`win-x64` y `win-arm64`) sin dejar rastro:** empaqueta juntos la app WinUI 3 y el servidor MCP (`AppExecutionAlias` `wolfware-mail-bridge-mcp.exe`) + ZIP portable opcional, sumas `.sha256` y *attestations* (`actions/attest@v4`).
- **Interfaz 100 % nativa Windows 11:** Fluent Design 2 (`MicaBackdrop Kind="BaseAlt"`, `Mica`, `DesktopAcrylicBackdrop`, barra de título `Tall`, `SettingsCard`, `NavigationView`, cero WebView), temas automáticos Claro / Oscuro / Alto Contraste e identidad visual oficial WolfWare.

---

## Arquitectura de la Solución / Solution Architecture

| Proyecto | Target | Responsabilidad |
| :--- | :--- | :--- |
| `WolfWare.MailBridge.Core` | `net11.0` | Dominio, cuentas, almacén DPAPI, localización `.resx` (ES/EN), Autodiscover, MailKit `5.1.1`, gestor de 7 clientes IA, `LogScrubber` y actividad |
| `WolfWare.MailBridge.McpServer` | `net11.0` | Servidor MCP dual (`stdio` + `--http` Streamable HTTP sobre `127.0.0.1`, `ModelContextProtocol 2.5.0`, **24 herramientas**, 0 bytes en `stdout` fuera de JSON-RPC) |
| `WolfWare.MailBridge.App` | `net11.0-windows10.0.26100.0` | Interfaz 100 % nativa WinUI 3 (`WindowsAppSDK 2.7.2`, `CommunityToolkit.WinUI 8.3`, MVVM), Fluent 2, bandeja del sistema con *Kill-Switch*, `StartupTask`, Guía visual y empaquetado MSIX |
| `WolfWare.MailBridge.Tests` | `net11.0` | Suite determinista `xunit.v3` (134 tests sin red externa): seguridad, DPAPI, localización ES/EN, Autodiscover v2, 7 clientes IA, 24 herramientas MCP, Streamable HTTP, adjuntos en RAM, activos Win32 y arquitectura |

---

## Seguridad, Contribuciones y Licencia / Security & License

- **User Guides / Guías de usuario:** [`docs/USER_GUIDE.md`](./docs/USER_GUIDE.md) (English) · [`docs/GUIA_USUARIO.md`](./docs/GUIA_USUARIO.md) (Español).
- **Architecture / Arquitectura técnica:** [`docs/ARCHITECTURE.md`](./docs/ARCHITECTURE.md).
- **Security Policy / Política de seguridad:** [`SECURITY.md`](./SECURITY.md).
- **Contributing / Contribuciones:** [`CONTRIBUTING.md`](./CONTRIBUTING.md).
- **Changelog / Registro de cambios:** [`CHANGELOG.md`](./CHANGELOG.md).
- **License / Licencia:** **GNU AGPL v3.0 (`AGPL-3.0-only`)** ([`LICENSE`](./LICENSE)) with mandatory attribution, trademark reservation, and dual commercial licensing option in [`NOTICE`](./NOTICE).

---

Desarrollado por **WolfWare Technology** (*AM Web Software y Marketing S.L.*, CIF `B16709016`, fundada en 2016) — Socio tecnológico integral para empresas: informática y soporte técnico presencial y remoto (montaje de servidores, workstations y equipos gaming), redes, ciberseguridad, nube privada, desarrollo web, software a medida e integración ERP.

[Web oficial](https://www.wolfware.pro) · [LinkedIn](https://www.linkedin.com/company/wolfware-technology/) · [X (`@WolfWareES`)](https://x.com/WolfWareES) · [Instagram (`@wolfwarees`)](https://www.instagram.com/wolfwarees/)
