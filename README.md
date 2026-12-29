<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="./assets/brand/wolfware-mail-bridge-horizontal-1line-obsidian.svg">
    <source media="(prefers-color-scheme: light)" srcset="./assets/brand/wolfware-mail-bridge-horizontal-1line-light.svg">
    <img alt="WolfWare Mail Bridge" src="./assets/brand/wolfware-mail-bridge-horizontal-1line-light.svg" height="64">
  </picture>
</p>

<p align="center">
  <strong>Aplicación nativa de escritorio para Windows 11 (WinUI 3) y servidor MCP local de correo IMAP/SMTP multicuenta con poderes totales, 100 % agnóstica de proveedor · Bilingüe automático (ES / fallback EN).</strong><br/>
  <em>Native Windows 11 (WinUI 3) desktop app &amp; full-powered local multi-account IMAP/SMTP MCP server — 100% provider-agnostic with automatic Spanish / English localization.</em>
</p>

<p align="center">
  <a href="https://github.com/LinkOfLight/wolfware-mail-bridge/actions/workflows/ci.yml">
    <img src="https://github.com/LinkOfLight/wolfware-mail-bridge/actions/workflows/ci.yml/badge.svg" alt="WolfWare CI">
  </a>
  <img src="https://img.shields.io/badge/WolfWare-Technology-0B0F17?labelColor=0A6847" alt="WolfWare Technology">
  <img src="https://img.shields.io/badge/.NET-11_%2F_WinUI_3-0B0F17?labelColor=141B26" alt=".NET 11 / WinUI 3">
  <img src="https://img.shields.io/badge/MCP-C%23_SDK_2.5-0A6847?labelColor=0B0F17" alt="MCP C# SDK 2.5">
  <img src="https://img.shields.io/badge/i18n-ES_%2F_EN_auto-0A6847?labelColor=141B26" alt="ES / EN automatic">
  <img src="https://img.shields.io/badge/License-AGPL--3.0--only-0B0F17?labelColor=141B26" alt="AGPL-3.0-only">
</p>

<p align="center">
  <strong>Guías visuales paso a paso / Visual User Guides:</strong>
  <a href="./docs/GUIA_USUARIO.md">Guía de Usuario en Español</a> ·
  <a href="./docs/USER_GUIDE.md">English User Guide</a>
</p>

---

## Cómo funciona / How It Works

```mermaid
flowchart LR
  AI["Asistentes de IA / AI Assistants<br/>ChatGPT · Claude · Antigravity<br/>Cursor · VS Code · Windsurf"]
  BRIDGE["WolfWare Mail Bridge<br/>WinUI 3 + MCP Server (MSIX)<br/>DPAPI · Permisos · 0 MB caché disco"]
  MAIL["Cualquier Buzón IMAP/SMTP<br/>Any IMAP/SMTP Provider<br/>SSL/TLS · STARTTLS fail-closed"]

  AI <-->|"MCP stdio local o Streamable HTTP<br/>(127.0.0.1 + token Bearer · 0 contraseñas)"| BRIDGE
  BRIDGE <-->|"TLS estricto"| MAIL
```

## Características principales / Key Features

- **Bilingüe automático en lenguaje de negocio (`ES` / fallback `EN`):** detecta el idioma principal de Windows (`es*` → castellano perfecto; cualquier otro idioma → inglés automáticamente), con selector en vivo sin reiniciar y **Guía visual** nativa integrada en la app.
- **Autodiscover v2 compatible con Outlook + fallback manual guiado:** DNS SRV (RFC 6186), **Microsoft / Outlook Autodiscover POX XML** (`_autodiscover._tcp` + redirecciones HTTPS seguras), Mozilla Autoconfig + ISPDB (dominio y raíz `MX`), sondeo TLS con resolución `CNAME`, respaldo automático ante XML obsoletos, autocuración de puertos (`465 SSL` ↔ `587 STARTTLS`) y detección de Webmail (`https://` obligatorio).
- **Recuento contrastable en vivo:** total del buzón y desglose exacto por carpetas (`Recibidos`, `Sin leer`, `Borradores`, `Enviados`, `Papelera`, `Spam` y personalizadas) + botón directo **«Abrir Webmail»**.
- **Bandeja y borradores 100 % en RAM (0 MB de caché en disco):** consulta carpetas, lee correos en texto limpio seguro, descarga adjuntos solo bajo petición y revisa/edita/envía borradores preparados por tu IA sin crear bases de datos locales.
- **Conexión en 1 clic con 7 IAs locales + acceso multiusuario web y móvil (`chatgpt.com`, `claude.ai` y apps móviles):** ChatGPT Desktop / Codex App y CLI, Google Antigravity, Claude Desktop, Claude Code, Cursor, VS Code y Windsurf (con copia `.bak`), más puente **opt-in Streamable HTTP + OAuth 2.1 nativo (PKCE `S256`, RFC 9728/8414/7591)** con **códigos personales por usuario/dispositivo y aislamiento estricto por buzón** (cada persona solo accede a su propia cuenta, tanto en escritorio con `--account` como desde el móvil/web vía Cloudflare Tunnel o OpenAI Secure Tunnel).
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
| `WolfWare.MailBridge.Tests` | `net11.0` | Suite determinista `xunit.v3` (130+ tests sin red externa): seguridad, DPAPI, localización ES/EN, Autodiscover v2, 7 clientes IA, 24 herramientas MCP, Streamable HTTP, adjuntos en RAM, activos Win32 y arquitectura |

---

## Seguridad, Contribuciones y Licencia

- **Guías de usuario:** [`docs/GUIA_USUARIO.md`](./docs/GUIA_USUARIO.md) (Español) · [`docs/USER_GUIDE.md`](./docs/USER_GUIDE.md) (English).
- **Arquitectura y guía técnica:** [`docs/ARCHITECTURE.md`](./docs/ARCHITECTURE.md).
- **Política de seguridad:** [`SECURITY.md`](./SECURITY.md).
- **Contribuciones (Issues y Pull Requests bienvenidos):** [`CONTRIBUTING.md`](./CONTRIBUTING.md).
- **Registro de cambios:** [`CHANGELOG.md`](./CHANGELOG.md).
- **Licencia:** **GNU AGPL v3.0 (`AGPL-3.0-only`)** ([`LICENSE`](./LICENSE)) con atribución obligatoria, reserva de marcas comerciales y opción de licenciamiento comercial dual en [`NOTICE`](./NOTICE).

---

Desarrollado por **WolfWare Technology** (*AM Web Software y Marketing S.L.*, CIF `B16709016`, fundada en 2016) — Socio tecnológico integral para empresas: informática y soporte técnico presencial y remoto (montaje de servidores, workstations y equipos gaming), redes, ciberseguridad, nube privada, desarrollo web, software a medida e integración ERP.

[Web oficial](https://www.wolfware.pro) · [LinkedIn](https://www.linkedin.com/company/wolfware-technology/) · [X (`@WolfWareES`)](https://x.com/WolfWareES) · [Instagram (`@wolfwarees`)](https://www.instagram.com/wolfwarees/)
