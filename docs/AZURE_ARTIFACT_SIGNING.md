# Guía de Firma Digital con Microsoft Artifact Signing (Azure) y Pruebas Locales

Esta guía explica paso a paso cómo activar la **firma digital automática sin secretos `.pfx`** con **Microsoft Artifact Signing** *(antes Azure Trusted Signing)* a nombre de **AM Web Software y Marketing S.L.** (*WolfWare Technology*) y cómo **probar WolfWare Mail Bridge en local en tu PC Windows 11** antes de entregarlo a clientes.

---

## Parte 1 — Probar WolfWare Mail Bridge en local hoy mismo (sin esperar al certificado)

Cada ejecución manual (`workflow_dispatch`) de [`.github/workflows/release.yml`](../.github/workflows/release.yml) genera automáticamente dos artefactos listos para descargar desde **GitHub → Actions → WolfWare Mail Bridge Release**:

### Opción A — Prueba inmediata con el ZIP Portable (30 segundos)
1. Descarga el artefacto `release-win-x64` desde GitHub Actions y descomprime `WolfWare-Mail-Bridge-*-win-x64-portable.zip`.
2. Ejecuta `WolfWare.MailBridge.App.exe` (no necesita instalar `.NET` ni permisos de administrador).
3. Añade una cuenta real de prueba, comprueba el recuento en vivo, abre la pestaña **Bandeja y borradores** y conecta tu IA en 1 clic desde **Conectar con tus IAs**.

### Opción B — Prueba real del paquete MSIX en tu Windows 11 (con `AppExecutionAlias`, `StartupTask` y desinstalación 100 % limpia)
Mientras se aprueba el certificado de Azure, el flujo manual genera `WolfWare-Mail-Bridge-*-win-x64-unsigned-dev.msix` con el OID oficial de Microsoft para pruebas locales:
1. Abre **Configuración de Windows → Sistema → Para programadores** y activa **Modo para desarrolladores** *(solo en tu PC de pruebas; tus clientes finales NO tendrán que activar esto cuando esté firmado con Azure)*.
2. Abre PowerShell en la carpeta donde descargaste el `.msix` y ejecuta:
   ```powershell
   Add-AppxPackage -Path .\WolfWare-Mail-Bridge-0.1.0-win-x64-unsigned-dev.msix -AllowUnsigned
   ```
3. Verifica en tu PC:
   - Aparece **WolfWare Mail Bridge** en el Menú Inicio con el icono oficial.
   - Al ejecutar `where.exe wolfware-mail-bridge-mcp.exe` devuelve la ruta estable `%LOCALAPPDATA%\Microsoft\WindowsApps\wolfware-mail-bridge-mcp.exe`.
   - Al conectar Claude Desktop o VS Code desde la app, se edita el archivo real en `%APPDATA%\Claude` o `%APPDATA%\Code` (gracias a *Flexible Virtualization*).
   - Al desinstalar desde **Configuración → Aplicaciones**, Windows elimina la app y todo el almacén virtualizado sin dejar rastro.

---

## Parte 2 — Configurar Microsoft Artifact Signing en Azure (~1–5 días laborables)

### Paso 1: Crear la cuenta de Artifact Signing en Azure Portal
1. Inicia sesión en [portal.azure.com](https://portal.azure.com) con una **suscripción de pago** (*Pay-As-You-Go*; no sirve cuenta gratuita/trial).
2. Busca **Artifact Signing** (o *Trusted Signing*) y pulsa **Crear**:
   - **Región:** `West Europe` (o `North Europe` / `Spain Central` si aparece disponible para el recurso).
   - **Tarifa:** **Basic** (\$9,99/mes — incluye 5 000 firmas/mes).
   - Anota el **Account Name** y el **Account URI / Endpoint** (por ejemplo, `https://weu.codesigning.azure.net/`).

### Paso 2: Completar la validación de identidad de empresa
1. Dentro del recurso → **Identity validations → New identity → Public**.
2. Introduce los datos exactos de **AM Web Software y Marketing S.L.** (tal como figuran en el Registro Mercantil y D-U-N-S): razón social, CIF `B16709016`, domicilio social, web `https://www.wolfware.pro` y representante legal.
3. Completa la verificación documental / identidad del administrador. El estado cambiará a **Completed** en **1–5 días laborables**.

### Paso 3: Crear el Certificate Profile (Public Trust)
1. En el recurso → **Certificate profiles → Create → Public Trust**.
2. Selecciona la identidad validada del Paso 2 y dale un nombre (por ejemplo `WolfWarePublicTrust`).
3. **MUY IMPORTANTE para MSIX:** abre el perfil creado y copia el valor exacto del campo **Subject** (tendrá un formato similar a `CN=AM Web Software y Marketing S.L., O=AM Web Software y Marketing S.L., L=..., S=..., C=ES`). Ese texto exacto irá en la variable `AZURE_SIGNING_PUBLISHER`.

### Paso 4: Configurar autenticación OIDC sin contraseñas para GitHub Actions
1. En Azure → **Microsoft Entra ID → App registrations → New registration** (nombre: `wolfware-mail-bridge-release`).
2. En **Certificates & secrets → Federated credentials → Add credential → GitHub Actions deploying Azure resources**:
   - **Organization:** `LinkOfLight`
   - **Repository:** `wolfware-mail-bridge`
   - **Entity type:** `Tag` → `*` *(o crea dos credenciales: una para rama `main` si quieres firmar pruebas `workflow_dispatch` y otra para tags `v*` / Environment `release`)*.
3. Ve a tu recurso de **Artifact Signing → Access control (IAM) → Add role assignment**:
   - Rol: **Artifact Signing Certificate Profile Signer**
   - Miembro: la app registrada `wolfware-mail-bridge-release`.

### Paso 5: Añadir 3 Secrets y 4 Variables en GitHub
En **GitHub → `LinkOfLight/wolfware-mail-bridge` → Settings → Secrets and variables → Actions**:

**Repository secrets (3):**
| Secret | Valor |
| :--- | :--- |
| `AZURE_CLIENT_ID` | Application (client) ID de `wolfware-mail-bridge-release` |
| `AZURE_TENANT_ID` | Directory (tenant) ID de Entra ID |
| `AZURE_SUBSCRIPTION_ID` | ID de tu suscripción de Azure |

**Repository variables (4):**
| Variable | Ejemplo |
| :--- | :--- |
| `AZURE_SIGNING_ENDPOINT` | `https://weu.codesigning.azure.net/` |
| `AZURE_SIGNING_ACCOUNT_NAME` | Nombre exacto de tu Artifact Signing Account |
| `AZURE_SIGNING_CERT_PROFILE` | `WolfWarePublicTrust` |
| `AZURE_SIGNING_PUBLISHER` | Subject exacto del perfil (`CN=AM Web Software y Marketing S.L., ...`) |

---

## Parte 3 — Publicar la v1.0.0 firmada para tus clientes
En cuanto esos 3 secrets y 4 variables estén guardados en GitHub, [`.github/workflows/release.yml`](../.github/workflows/release.yml) detectará automáticamente `signing_mode=azure`, sellará el `Publisher` oficial en `Package.appxmanifest`, firmará con HSM + sello de tiempo RFC 3161 tanto los paquetes `.msix` (`win-x64` y `win-arm64`) como los ejecutables del ZIP Portable, verificará todas las firmas (*fail-closed*) y publicará la GitHub Release lista para instalar en cualquier PC Windows 11 con doble clic.
