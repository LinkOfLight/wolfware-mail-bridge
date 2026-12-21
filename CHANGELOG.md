# Registro de cambios (Changelog)

Todos los cambios relevantes de **WolfWare Mail Bridge** (`wolfware-mail-bridge`) se documentan en este archivo.

El formato sigue [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y el versionado se rige por [Versionado Semántico](https://semver.org/lang/es/).

## [Unreleased]

### Añadido
- **Aplicación de escritorio nativa Windows 11 (WinUI 3 / Fluent Design 2):**
  - Material translúcido **`MicaBackdrop Kind="BaseAlt"`** por defecto con selectores en vivo de **Material de ventana** (*Mica Alt*, *Mica clásico* y *Acrílico translúcido*) y **Tema visual** (*Sistema*, *Claro*, *Oscuro*) con soporte completo de **Alto Contraste** y accesibilidad (`AutomationProperties`).
  - Barra de título `Tall` (`48 px`) con botones de ventana transparentes, panel lateral estilizado, superficie elevada redondeada (`CornerRadius="8,0,0,0"`), transiciones nativas `EntranceNavigationTransitionInfo` y acento visual Esmeralda WolfWare.
  - **Panel «Mis cuentas»:** gestión multicuenta IMAP/SMTP, recuento en vivo contrastable por carpeta (`Recibidos`, `Sin leer`, `Borradores`, `Enviados`, `Papelera`, `Spam` y personalizadas) y botón directo «Abrir Webmail».
  - **Pestaña «Bandeja y borradores» 100 % en memoria RAM (0 MB de caché en disco):** listado de carpetas, lectura de correos en texto limpio, descarga explícita de adjuntos y revisión/edición/envío/eliminación de borradores sin crear bases de datos locales.
  - **Pestaña «Conectar con tus IAs»:** autoconfiguración en 1 clic (con copia `.bak` y preservación de otros servidores) para ChatGPT/Codex, Antigravity, Claude Desktop, Claude Code, Cursor, VS Code y Windsurf, más bloque universal JSON/TOML/`stdio` y prompts listos para copiar.
  - **Pestaña «Permisos y actividad»:** control por cuenta (*Solo lectura*, *Lectura y borradores*, *Poderes totales supervisados* y **Modo Autónomo Total**), registro local de actividad, selector de idioma en vivo, interruptor de autoarranque nativo MSIX (`StartupTask`) y comportamiento de bandeja del sistema.
  - **Guía visual integrada** dentro de la app y documentación paso a paso en español ([`docs/GUIA_USUARIO.md`](./docs/GUIA_USUARIO.md)) e inglés ([`docs/USER_GUIDE.md`](./docs/USER_GUIDE.md)), más guía técnica de arquitectura ([`docs/ARCHITECTURE.md`](./docs/ARCHITECTURE.md)).
  - **Bandeja del sistema (*System Tray*) e instancia única:** icono nativo en el área de notificación con menú contextual (*Abrir*, *Actualizar recuento*, *Salir*), minimizable al cerrar y restauración automática al relanzar la aplicación.
- **Servidor MCP local (`WolfWare.MailBridge.McpServer`):**
  - 22 herramientas sobre `stdio` (`ModelContextProtocol 2.5.0`) con 0 bytes en `stdout` fuera de JSON-RPC y trazas saneadas exclusivamente por `stderr`.
  - Lectura completa, búsqueda avanzada con filtros y paginación, hilos (`Message-ID`/`In-Reply-To`/`References`), metadatos y descarga segura de adjuntos, borradores, envío, respuesta, reenvío y organización de carpetas (`SPECIAL-USE`).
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
