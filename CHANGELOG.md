# Registro de cambios (Changelog)

Todos los cambios relevantes de **WolfWare Mail Bridge** (`wolfware-mail-bridge`) se documentan en este archivo.

El formato sigue [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y el versionado se rige por [Versionado Semántico](https://semver.org/lang/es/).

## [Unreleased]

## [1.0.0] - 2027-01-02

### Añadido
- **Aplicación de escritorio nativa Windows 11 (WinUI 3 / Fluent Design 2):**
  - Material translúcido **`MicaBackdrop Kind="BaseAlt"`** por defecto con selectores en vivo de **Material de ventana** (*Mica Alt*, *Mica clásico* y *Acrílico translúcido*) y **Tema visual** (*Sistema*, *Claro*, *Oscuro*) con soporte completo de **Alto Contraste** y accesibilidad (`AutomationProperties`).
  - Barra de título `Tall` (`48 px`) con botones de ventana transparentes, panel lateral estilizado, superficie elevada redondeada (`CornerRadius="8,0,0,0"`), transiciones nativas `EntranceNavigationTransitionInfo` y acento visual Esmeralda WolfWare.
  - **Panel «Mis cuentas»:** gestión multicuenta IMAP/SMTP, recuento en vivo contrastable por carpeta (`Recibidos`, `Sin leer`, `Borradores`, `Enviados`, `Papelera`, `Spam` y personalizadas) y botón directo «Abrir Webmail».
  - **Pestaña «Bandeja y borradores» 100 % en memoria RAM (0 MB de caché en disco):** listado de carpetas, lectura de correos en texto limpio, descarga explícita de adjuntos y revisión/edición/envío/eliminación de borradores sin crear bases de datos locales.
  - **Pestaña «Conectar con tus IAs»:** autoconfiguración en 1 clic (con copia `.bak` y preservación de otros servidores) para ChatGPT/Codex, Antigravity, Claude Desktop, Claude Code, Cursor, VS Code y Windsurf, puente opcional **Streamable HTTP + OAuth 2.1 nativo (PKCE `S256`, RFC 9728/8414/7591)** con **perfiles de acceso por usuario/dispositivo y aislamiento estricto por buzón** (para conectar **ChatGPT Web/Móvil** y **Claude.ai Web/Móvil** sirviendo simultáneamente a varios usuarios sin cruzar buzones), bloque universal JSON/TOML/`stdio` y prompts listos para copiar.
  - **Pestaña «Permisos y actividad»:** botón global de emergencia (**Detener acceso IA**), restricción opcional de adjuntos salientes a una carpeta segura, control por cuenta (*Solo lectura*, *Lectura y borradores*, *Poderes totales supervisados*, **Modo Autónomo Total**, bloqueo automático de **Spam/Junk**, carpetas ocultas personalizadas, límite horario de envíos autónomos y revisión en borrador para envíos con adjuntos), registro local de actividad, selector de idioma en vivo, autoarranque nativo MSIX (`StartupTask`) y comportamiento de bandeja del sistema.
  - **Pulido Fluent Design 2:** `InfoBadge` semánticos en la navegación (`CriticalDotInfoBadgeStyle` cuando la parada de emergencia está activa y `SuccessDotInfoBadgeStyle` cuando el puente web HTTP está en marcha), barra global `InfoBar` de emergencia, menú contextual del *System Tray* con pausa/reanudación de IA, banner adaptable sin recortes en *Bandeja y borradores*, selectores alineados uniformemente y ruta local limpia (`%LOCALAPPDATA%\WolfWare\MailBridge`) en *Acerca de*.
  - **Guía visual integrada** dentro de la app y documentación paso a paso en español ([`docs/GUIA_USUARIO.md`](./docs/GUIA_USUARIO.md)) e inglés ([`docs/USER_GUIDE.md`](./docs/USER_GUIDE.md)), más guía técnica de arquitectura ([`docs/ARCHITECTURE.md`](./docs/ARCHITECTURE.md)).
  - **Bandeja del sistema (*System Tray*) e instancia única:** icono nativo en el área de notificación con menú contextual (*Abrir*, *Actualizar recuento*, *Detener/Reanudar acceso IA*, *Salir*), minimizable al cerrar y restauración automática al relanzar la aplicación.
- **Servidor MCP local dual (`WolfWare.MailBridge.McpServer`):**
  - **24 herramientas** sobre `stdio` (por defecto, 0 bytes en `stdout` fuera de JSON-RPC) y transporte opcional **Streamable HTTP** (`--http --port 38421` mediante `ModelContextProtocol.AspNetCore 2.5.0`, ligado exclusivamente a `127.0.0.1`, validación estricta de `Origin` anti-DNS-rebinding, token Bearer DPAPI verificado en tiempo constante y cabeceras `Cache-Control: private, no-store`).
  - Nuevas herramientas **`read_attachment`** (lectura 100 % en RAM de PDF con PdfPig, Word `.docx` y Excel `.xlsx` nativos anti-XXE/anti-ZIP-bomb, texto/CSV/JSON/HTML e imágenes multimodales PNG/JPEG/WebP/GIF con validación de *magic bytes*) y **`search_contacts`** (búsqueda rápida de contactos frecuentes por cabeceras sin descargar cuerpos).
  - Presupuesto inteligente de tokens por defecto en `get_email` (`12 000` caracteres, ajustable) y `get_thread` (`8` mensajes × `4 000` caracteres, ajustable).
  - Lectura completa, búsqueda avanzada con filtros y paginación, hilos (`Message-ID`/`In-Reply-To`/`References`), metadatos y descarga segura de adjuntos, borradores, envío, respuesta, reenvío y organización de carpetas (`SPECIAL-USE`).
- **CI y Release optimizados:** ejecución paralela de *guardrails* rápidos (`ubuntu-latest`), compilación/tests (`windows-latest`), verificación paralela de paquetes `win-x64` y `win-arm64`, caché NuGet compartida en CI y Release, auditoría `NuGetAudit` integrada en `restore`, publicación de GitHub Release sobre `ubuntu-latest` y prueba real dual (`stdio` + Streamable HTTP `127.0.0.1`) sobre el binario con runtime compartido.
- **Preparación para registros y directorios MCP:** manifiesto oficial [`server.json`](./server.json) (esquema `2025-12-11`), manifiesto de verificación [`glama.json`](./glama.json), workflow automatizado OIDC verificado con Cosign (`.github/workflows/publish-mcp-registry.yml`) para el **Official MCP Registry**, validación de manifiestos en `Test-RepoGuardrails.ps1` y [`README.md`](./README.md) bilingüe con guía rápida y tabla de las 24 herramientas MCP.
- **Motor Autodiscover v2 compatible con Outlook y proveedores estándar:**
  - Cascada de 4 fases: DNS SRV RFC 6186 (`_imaps`/`_imap`/`_submissions`/`_submission`), protocolo **Microsoft / Outlook Autodiscover POX XML** (`_autodiscover._tcp`, `POST /autodiscover/autodiscover.xml`, salto `http://` → `https://`, `<Action>redirectUrl</Action>` y `<Action>redirectAddr</Action>`), Mozilla Autoconfig XML + ISPDB por dominio y raíz `MX`, y sondeo TLS con resolución de `CNAME` y hosts derivados del `MX`.
  - Respaldo automático ante XML obsoletos tras migraciones, autocuración de puertos/cifrado divididos (`465 SSL` ↔ `587 STARTTLS`, `993 SSL` ↔ `143 STARTTLS`) y sincronización automática puerto ↔ cifrado en el asistente manual.
- **Localización automática ES/EN:** detección del idioma principal de Windows (`es*` → español; cualquier otro → inglés) con cambio instantáneo en la interfaz y paridad completa en `BridgeResources.resx` / `BridgeResources.es.resx`.
- **Empaquetado MSIX-first y Portable optimizado (`win-x64` y `win-arm64`):**
  - Runtime `.NET 11` único compartido entre la aplicación WinUI 3 y el servidor MCP (`AppExecutionAlias` `wolfware-mail-bridge-mcp.exe`), compresión `SmallestSize`, integración OIDC con **Microsoft Artifact Signing** ([`docs/AZURE_ARTIFACT_SIGNING.md`](./docs/AZURE_ARTIFACT_SIGNING.md)), sumas `.sha256` (LF estándar) y *provenance attestations* (`actions/attest@v4`).

### Seguridad
- **Almacén cifrado DPAPI y ACLs NTFS:** contraseñas cifradas exclusivamente con Windows DPAPI (`CurrentUser` + entropía por cuenta), permisos NTFS restringidos al usuario actual sin herencia (`WindowsAclGuard`), sincronización por `Mutex` entre procesos y escrituras atómicas con recuperación `.corrupt.*.bak`.
- **Validaciones *fail-closed* y saneamiento:** TLS estricto con verificación de revocación, parser XML anti-XXE, validación anti-SSRF en `ConnectCallback` (bloqueo de IPs privadas/reservadas/loopback), `AttachmentPathGuard` contra *path traversal*, symlinks, rutas UNC, NTFS ADS, rutas sensibles y marca Mark-of-the-Web (`:Zone.Identifier`) en descargas.
- **Defensa anti-*prompt injection* y anti-ReDoS:** delimitación criptográfica por invocación (`[BOUNDARY:<nonce>]`) en lectura MCP, confirmación local obligatoria para cuentas supervisadas, `HtmlEmailProcessor` lineal $O(N)$ y `LogScrubber` con `RegexOptions.NonBacktracking` y timeout estricto.

### Corregido
- Regenerado `AppIcon.ico` con frames DIB BMP de 32 bits nativos Win32 (16..128 px) + 256 px PNG y secuencia oficial `NIM_ADD` → `NIM_SETVERSION(4)` → `NIM_MODIFY(NIF_SHOWTIP)` para garantizar la visibilidad del icono en el área de notificación de Windows 11.
- Compatibilidad con **OneDrive Files On-Demand** al distinguir marcadores cloud frente a symlinks/junctions reales y respaldo automático en la extracción de adjuntos y detección de carpetas especiales.
- Verificación en CI de cabeceras PE (`AMD64`/`ARM64`), ausencia de `.pdb` en producción, copia explícita de activos y prueba real *stdio* JSON-RPC del servidor MCP.
- Actualizadas las dependencias base a `MailKit 5.2.0` y `azure/login@v3` (Node 24) en el flujo de release.

[Unreleased]: https://github.com/LinkOfLight/wolfware-mail-bridge/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/LinkOfLight/wolfware-mail-bridge/releases/tag/v1.0.0
