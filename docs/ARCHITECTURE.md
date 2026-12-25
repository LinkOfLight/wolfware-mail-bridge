# Arquitectura y Guía Técnica para Colaboradores

Esta guía resume la arquitectura, convenciones técnicas e invariantes de seguridad de **WolfWare Mail Bridge** para facilitar el trabajo a cualquier desarrollador o colaborador que quiera revisar el código, abrir un *Issue* o enviar un *Pull Request*.

---

## 1. Estructura de la solución (`WolfWare.MailBridge.sln`)

La solución está dividida en 4 proyectos con separación estricta de responsabilidades:

| Proyecto | Target | Responsabilidad | Restricciones de dependencia |
| :--- | :--- | :--- | :--- |
| `src/WolfWare.MailBridge.Core` | `net11.0` | Dominio, gestión multicuenta, almacén cifrado DPAPI, perfiles multiusuario y alcance `McpCallerScope`, localización ES/EN, motor Autodiscover v2, servicios IMAP/SMTP (`MailKit 5`), extracción de adjuntos en RAM (`PdfPig` + OOXML nativo), gestor de clientes MCP, `LogScrubber`, `SendRateLimiter` e historial de actividad | **Cero dependencias** de WinUI 3 (`Microsoft.WindowsAppSDK`) ni de `ModelContextProtocol` |
| `src/WolfWare.MailBridge.McpServer` | `net11.0` | Ejecutable dual de servidor MCP (`stdio` por defecto + `--http` Streamable HTTP sobre `127.0.0.1` con OAuth 2.1 PKCE `S256`, **24 herramientas**, 0 bytes en `stdout` fuera de JSON-RPC y logs saneados en `stderr`) | Depende únicamente de `Core`, `Microsoft.AspNetCore.App`, `Microsoft.Extensions.Hosting`, `ModelContextProtocol` y `ModelContextProtocol.AspNetCore` |
| `src/WolfWare.MailBridge.App` | `net11.0-windows10.0.26100.0` | Aplicación de escritorio 100 % nativa **WinUI 3 / Fluent Design 2** (MVVM con `CommunityToolkit.Mvvm`), bandeja del sistema con *Kill-Switch*, instancia única, gestor del puente web, `StartupTask` y empaquetado MSIX | Depende de `Core`, `Microsoft.WindowsAppSDK` y `CommunityToolkit.WinUI` |
| `tests/WolfWare.MailBridge.Tests` | `net11.0` | Suite determinista **xUnit v3** (130+ pruebas sin llamadas a red externa real) | Prueba `Core`, `McpServer`, OAuth 2.1, aislamiento multiusuario, extracción PDF/DOCX/XLSX/imágenes, paridad ES/EN, activos e invariantes arquitectónicos |

La gestión centralizada de versiones NuGet se define en [`Directory.Packages.props`](../Directory.Packages.props) y la configuración común del compilador en [`Directory.Build.props`](../Directory.Build.props).

---

## 2. Subsistemas clave

### 2.1 Almacén local compartido y credenciales (`Core/Accounts`, `Core/Security`)
- **Directorio compartido App ↔ MCP Server:** `%LOCALAPPDATA%\WolfWare\MailBridge\`.
  - En instalaciones **MSIX**, Windows virtualiza automáticamente este contenedor y lo elimina por completo al desinstalar la aplicación (excepto las rutas de clientes MCP explícitamente declaradas en `FileSystemWriteVirtualization` dentro de `Package.appxmanifest`).
- **Cifrado de contraseñas:** exclusivamente con **Windows DPAPI** (`ProtectedData`, `DataProtectionScope.CurrentUser` con entropía dedicada por cuenta). Nunca se guardan contraseñas en JSON, TOML, logs ni respuestas MCP.
- **Integridad y concurrencia:**
  - `WindowsAclGuard`: restringe el directorio de datos y archivos `.dpapi` al SID del usuario actual de Windows con herencia desactivada.
  - `NamedMutexGuard`: sincronización inter-proceso entre la app WinUI 3 y el servidor MCP.
  - `AtomicFileStorage`: escrituras atómicas (`tmp` → `Replace`/`Move`) con respaldo `.corrupt.<hash>.bak` si un archivo se daña.

### 2.2 Motor Autodiscover v2 (`Core/Autodiscover`)
El asistente descubre y valida servidores IMAP/SMTP en una cascada de 4 fases con verificación real de credenciales y respaldo automático ante configuraciones obsoletas:
1. **DNS SRV RFC 6186:** `_imaps._tcp`, `_imap._tcp`, `_submissions._tcp`, `_submission._tcp`.
2. **Microsoft / Outlook Autodiscover POX XML:** `SRV _autodiscover._tcp`, `POST /autodiscover/autodiscover.xml`, salto seguro `http://` → `https://`, `<Action>redirectUrl</Action>` y `<Action>redirectAddr</Action>`.
3. **Mozilla Thunderbird Autoconfig XML + ISPDB:** `autoconfig.<dominio>`, `/.well-known/autoconfig/mail/config-v1.1.xml` y catálogo ISPDB por dominio del correo y por dominio raíz del registro `MX` (enviando solo el dominio público, nunca credenciales).
4. **Sondeo TLS en vivo:** `mail.`, `imap.`, `smtp.`, `correo.`, destino real `CNAME`, registros `MX` y hosts derivados de la raíz `MX`.

- Si un archivo XML está obsoleto tras una migración y falla el acceso, el motor continúa hacia las siguientes fuentes en lugar de detenerse.
- Si un protocolo autentica y el otro falla por puerto/firewall, prueba automáticamente el puerto/cifrado estándar alternativo en el mismo host (`465 SSL` ↔ `587 STARTTLS`, `993 SSL` ↔ `143 STARTTLS`).
- Todo el tráfico de descubrimiento aplica protección anti-SSRF (validación de IPs públicas en `ConnectCallback`), HTTPS estricto y parser XML con `DtdProcessing.Prohibit` y `XmlResolver = null` (anti-XXE).

### 2.3 Motor IMAP/SMTP sin caché en disco (`Core/Mail`)
- Basado en **MailKit 5 / MimeKit** con TLS *fail-closed* (`CheckCertificateRevocation = true`, prohibido `SecureSocketOptions.None` o callbacks que omitan certificados).
- **Cero caché local de correos en disco:** la pestaña *Bandeja y borradores* opera 100 % en memoria RAM bajo demanda (sin SQLite ni bases de datos locales).
- Metadatos de adjuntos vía `BODYSTRUCTURE` (cero descarga binaria innecesaria) y descarga por partes (`GetBodyPartAsync`) con límites de tamaño y `AttachmentPathGuard` (protección contra *path traversal*, symlinks, rutas UNC, NTFS ADS, dispositivos Win32 y rutas sensibles del perfil).
- `HtmlEmailProcessor`: conversión HTML → texto plano y sanitizador HTML saliente por lista blanca en tiempo lineal $O(N)$ sin expresiones regulares vulnerables a ReDoS.

### 2.4 Servidor MCP dual (`stdio` + Streamable HTTP / OAuth 2.1) y aislamiento multiusuario (`McpServer`)
- Implementa **24 herramientas MCP** con `ModelContextProtocol 2.5.0` (incluyendo `read_attachment` en RAM con `AttachmentContentExtractor` / `OfficeAttachmentExtractor`, `search_contacts` vía `ContactEnvelopeAggregator` y presupuestos de caracteres en `get_email`/`get_thread`).
- **Transporte `stdio` (por defecto):** `stdout` reservado estrictamente a JSON-RPC; soporta `--account <id-o-email>` para fijar un único buzón en escritorios compartidos.
- **Transporte Streamable HTTP (`--http --port 38421`, *opt-in*):** ligado exclusivamente a `IPAddress.Loopback` (`127.0.0.1`), validación estricta de `Origin` (anti-DNS-rebinding), `/health` restringido a loopback sin `X-Forwarded-Host` y soporte nativo **OAuth 2.1 + PKCE `S256` + RFC 9728 + RFC 8414 + RFC 7591** (`OAuth21Endpoints`, `OAuth21AuthorizePage`, `OAuth21SessionStore`) con página de consentimiento CSP-strict sin `<style>` ni `<script>` inline.
- **Aislamiento multiusuario anti-IDOR:** cada perfil creado en `WebMcpClientProfileStore` fija `AllowedAccountIds` y se propaga mediante `McpCallerScopeAmbient` (`AsyncLocal`) en cada petición stateless HTTP, filtrando `list_accounts` y `ResolveAccountAsync` y permitiendo revocación inmediata (0 ms).
- **Guardarraíles fail-closed:** `AppPreferencesStore.LoadStrict()` para el *Kill-Switch* global y carpeta segura de adjuntos salientes, `FolderAccessPolicy` por segmentos IMAP (bloqueo de Spam + carpetas ocultas anidadas), `SendRateLimiter` con reserva atómica bajo `Mutex` (`TryAcquireSlot`/`ReleaseSlot`), confirmación obligatoria en borrador para envíos con adjuntos y delimitadores anti-*prompt injection* (`[BOUNDARY:<nonce>]`).

### 2.5 Interfaz nativa WinUI 3 (`App`)
- **100 % nativa WinUI 3 / Fluent Design 2:** cero `WebView`, cero HTML/CSS para la interfaz.
- Materiales nativos (`MicaBackdrop Kind="BaseAlt"`, `Mica`, `DesktopAcrylicBackdrop`), barra de título `Tall` (`48 px`) con botones de ventana transparentes, soporte automático **Claro / Oscuro / Alto Contraste**, navegación por teclado y `AutomationProperties`.
- **Instancia única:** `Program.cs` (`DISABLE_XAML_GENERATED_MAIN`) usa `AppInstance.FindOrRegisterForKey` para restaurar la ventana existente si la app está minimizada en el área de notificación.
- **Área de notificación (*System Tray*):** `TrayIconController` usa `AppIcon.ico` con frames **DIB BMP de 32 bits** (16..128 px) + 256 px PNG y secuencia Win32 `NIM_ADD` → `NIM_SETVERSION(4)` → `NIM_MODIFY(NIF_SHOWTIP)`.
- **Localización ES/EN:** todos los textos viven en [`BridgeResources.resx`](../src/WolfWare.MailBridge.Core/Localization/BridgeResources.resx) (inglés, fallback universal) y [`BridgeResources.es.resx`](../src/WolfWare.MailBridge.Core/Localization/BridgeResources.es.resx) (español). La paridad exacta de claves se valida automáticamente en los tests.

---

## 3. Estándares de calidad, compilación y empaquetado

### Requisitos de compilación
- Windows 10 (2004+) / Windows 11 con **.NET 11 SDK** (ver [`global.json`](../global.json)).
- La solución compila con `TreatWarningsAsErrors=true`, `Nullable=enable` y `AnalysisLevel=latest-recommended`.
- No utilices `#pragma warning disable`, `<NoWarn>` ni bloques `catch {}` vacíos.

### Comandos principales
```powershell
# Compilar la solución en Release (cero advertencias)
dotnet build WolfWare.MailBridge.sln -c Release -p:Platform=x64

# Ejecutar toda la suite de tests xUnit v3 (125+ tests deterministas)
dotnet test tests/WolfWare.MailBridge.Tests/WolfWare.MailBridge.Tests.csproj -c Release

# Comprobar vulnerabilidades y paquetes deprecados
dotnet package list --vulnerable --include-transitive
dotnet package list --deprecated
```

### Empaquetado compartido MSIX y Portable
Para reducir el tamaño final de descarga, la app WinUI 3 y `WolfWare.MailBridge.McpServer.exe` comparten un **único runtime `.NET 11`** en el directorio raíz mediante:
- [`scripts/Test-RepoGuardrails.ps1`](../scripts/Test-RepoGuardrails.ps1): verifica secretos, `#pragma`/`<NoWarn>`, `catch {}` vacíos, TLS fail-closed, cero WebView y colores del Brand Kit en CI y Release.
- [`scripts/Stage-SharedMcpPayload.ps1`](../scripts/Stage-SharedMcpPayload.ps1): calcula el delta de archivos exclusivos de `McpServer` (incluyendo `Microsoft.AspNetCore.App` y preservando la versión mayor en colisiones de DLL) sin duplicar bibliotecas ni colisionar en MSIX.
- [`scripts/Verify-PeArchitecture.ps1`](../scripts/Verify-PeArchitecture.ps1): verifica las cabeceras PE exactas (`AMD64 0x8664` / `ARM64 0xAA64`).
- [`scripts/Test-McpSmoke.ps1`](../scripts/Test-McpSmoke.ps1): valida el arranque real *stdio* JSON-RPC `initialize` con 0 bytes ajenos en `stdout` y el puente Streamable HTTP + descubrimiento OAuth 2.1 (`/.well-known/*`, `401` RFC 9728 y `403` anti-DNS-rebinding).

---

## 4. Reglas clave al contribuir

1. **100 % agnóstico de proveedor:** no incluyas dominios reales de clientes, servidores particulares ni credenciales en código, tests o documentación (usa exclusivamente dominios RFC 2606 como `example.com`, `example.org` o `example.net`).
2. **Lenguaje claro de negocio:** todos los mensajes visibles en la interfaz deben estar redactados en español e inglés comprensibles para usuarios no técnicos (sin excepciones crudas ni códigos internos en pantalla).
3. **Paridad de localización:** cualquier clave añadida a `BridgeResources.resx` debe añadirse también a `BridgeResources.es.resx`.
4. **Identidad visual:** respeta los activos oficiales en `assets/brand/` y la paleta dual WCAG 2.2 AA/AAA definida en `Themes/BrandTheme.xaml` (soporte obligatorio para Claro, Oscuro y Alto Contraste).
