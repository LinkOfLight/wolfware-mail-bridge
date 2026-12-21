<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="../assets/brand/wolfware-mail-bridge-horizontal-1line-obsidian.svg">
    <source media="(prefers-color-scheme: light)" srcset="../assets/brand/wolfware-mail-bridge-horizontal-1line-light.svg">
    <img alt="WolfWare Mail Bridge" src="../assets/brand/wolfware-mail-bridge-horizontal-1line-light.svg" height="56">
  </picture>
</p>

# Guía de Usuario — WolfWare Mail Bridge (Español)

> **Language / Idioma:** **Español** · [Read this guide in English (`USER_GUIDE.md`)](./USER_GUIDE.md)

Bienvenido a **WolfWare Mail Bridge**, la aplicación nativa de Windows 11 que conecta tus cuentas de correo electrónico con tus asistentes de inteligencia artificial (ChatGPT, Claude, Google Antigravity, Cursor, VS Code, Windsurf y cualquier otro compatible con MCP) de forma **privada, sencilla y sin exponer jamás tu contraseña**.

---

## 1. ¿Cómo funciona? (Mapa visual rápido)

```mermaid
flowchart LR
  IA["1. Tus asistentes de IA<br/>(ChatGPT, Claude, Antigravity,<br/>Cursor, VS Code, Windsurf)"]
  BRIDGE["2. WolfWare Mail Bridge<br/>(Instalado en tu PC Windows)<br/>• Contraseñas cifradas con Windows<br/>• Control de permisos por cuenta<br/>• 0 MB de caché de correos en disco"]
  MAIL["3. Tus cuentas de correo<br/>(Cualquier proveedor profesional<br/>o personal IMAP/SMTP con TLS)"]

  IA <-->|"Órdenes seguras locales<br/>(sin ver tu contraseña)"| BRIDGE
  BRIDGE <-->|"Conexión cifrada directa<br/>(SSL/TLS o STARTTLS)"| MAIL
```

**Cuatro garantías clave para tu tranquilidad:**
1. **Tus contraseñas nunca salen de tu ordenador:** Windows las cifra con tu propia sesión de usuario (DPAPI). Ninguna IA ve nunca tu contraseña.
2. **Cero desorden en tu disco duro:** la pestaña *Bandeja y borradores* funciona **100 % en memoria RAM** bajo demanda. No crea bases de datos locales ni descarga tu buzón al disco (solo se guardan los archivos adjuntos que tú pidas descargar).
3. **Desinstalación 100 % limpia:** al instalar el paquete **MSIX**, Windows mantiene la aplicación y el servidor local juntos en un contenedor limpio. Si un día la desinstalas, Windows borra todo sin dejar rastro.
4. **Idioma automático:** al abrirse, la aplicación detecta automáticamente el idioma principal de Windows: si tu Windows está en español se muestra en **castellano**; en cualquier otro idioma cambia automáticamente a **inglés** (y puedes cambiarlo al instante en *Permisos y actividad*).

---

## 2. Instalación en 1 clic y desinstalación sin rastro

### Opción recomendada: Paquete MSIX (Windows 11)
1. Descarga desde la sección **Releases** de GitHub el archivo:
   - `WolfWare-Mail-Bridge-*-win-x64.msix` para la gran mayoría de ordenadores Windows (Intel / AMD).
   - `WolfWare-Mail-Bridge-*-win-arm64.msix` para equipos ARM64 (Surface / Copilot+ PC).
2. Haz doble clic sobre el archivo `.msix` y pulsa **Instalar**.
3. No necesitas instalar `.NET` ni programas adicionales: todo viene incluido.
4. **Para desinstalar sin dejar rastro:** haz clic derecho en *WolfWare Mail Bridge* en el menú Inicio → **Desinstalar**. Windows eliminará la aplicación, el puente local y todos sus datos cifrados automáticamente.

### Opción alternativa: ZIP Portable
Si prefieres no instalar un paquete MSIX, descarga `WolfWare-Mail-Bridge-*-portable.zip`, descomprímelo en una carpeta y ejecuta `WolfWare.MailBridge.App.exe`.

---

## 3. Empieza en 4 pasos claros

```mermaid
flowchart TD
  P1["Paso 1: Mis cuentas<br/>Añade tu correo y contraseña (Modo fácil)"]
  P2["Paso 2: Conectar con tus IAs<br/>Pulsa 'Conectar en 1 clic' junto a tu IA"]
  P3["Paso 3: Bandeja y borradores<br/>Contrasta recuentos reales y revisa borradores en RAM"]
  P4["Paso 4: Permisos y actividad<br/>Elige Modo Supervisado o Modo Autónomo Total"]

  P1 --> P2 --> P3 --> P4
```

### Paso 1 · Añadir tus cuentas de correo (*Mis cuentas*)
1. Abre **WolfWare Mail Bridge** y pulsa **«Añadir cuenta»**.
2. **Modo fácil (recomendado):** escribe únicamente tu **Correo electrónico**, tu **Contraseña** (o contraseña de aplicación si tu proveedor usa verificación en dos pasos) y, si quieres, un **Nombre visible** (por ejemplo *Comercial* o *Personal*).
3. Pulsa **«Detectar y conectar»**. La aplicación buscará automáticamente los servidores seguros de tu proveedor, detectará tu enlace de Webmail y comprobará que puede recibir y enviar correos.
4. **¿Y si tu proveedor no publica configuración automática?** Se desplegará automáticamente **«Configuración manual»**, donde podrás indicar:
   - **Servidor entrante (IMAP — para recibir correos):** servidor, puerto (habitualmente `993` con *SSL/TLS implícito* o `143` con *STARTTLS*).
   - **Servidor saliente (SMTP — para enviar correos):** servidor, puerto (habitualmente `465` con *SSL/TLS implícito* o `587` con *STARTTLS*).
   - **Enlace de Webmail (opcional):** siempre comenzando por `https://`.
5. Pulsa **«Guardar cuenta»**. Puedes añadir tantas cuentas como necesites y elegir cuál será tu **cuenta predeterminada**.

### Contraste en vivo y acceso rápido a tu Webmail
En cada tarjeta de **Mis cuentas** verás:
- **Recuento contrastable en vivo:** total de correos en tu buzón y desglose exacto por **Recibidos**, **Sin leer**, **Borradores**, **Enviados**, **Papelera**, **Spam** y carpetas personalizadas, junto con la hora de comprobación. Así podrás contrastar en 1 segundo lo que dice tu IA frente al buzón real.
- **Botón «Abrir Webmail»:** abre tu correo web en tu navegador predeterminado con un clic (verificando siempre conexión segura `https://`).

---

### Paso 2 · Conectar con tus IAs en 1 clic (*Conectar con tus IAs*)
WolfWare Mail Bridge detecta automáticamente en Windows:
- **ChatGPT Desktop / Codex App y Codex CLI**
- **Google Antigravity**
- **Claude Desktop**
- **Claude Code**
- **Cursor**
- **VS Code (GitHub Copilot / MCP)**
- **Windsurf**

1. Pulsa **«Conectar en 1 clic»** junto a las aplicaciones de IA que utilices.
2. Antes de guardar ningún cambio, WolfWare Mail Bridge crea automáticamente una **copia de seguridad (`.bak`)** de tu archivo de configuración y mantiene intactos todos tus otros servidores MCP.
3. Si tu aplicación de IA ya estaba abierta, ciérrala y vuelve a abrirla una vez.
4. **¿Usas otra IA compatible con MCP?** Despliega **«Configuración universal»** y copia en 1 clic el bloque **JSON**, **TOML** o el comando `stdio`.
5. **Instrucciones recomendadas:** despliega **«Instrucciones recomendadas para tu IA»** y copia el texto del **Modo Supervisado** o del **Modo Autónomo Total** para pegarlo en las instrucciones personalizadas de tu IA. Ambos incluyen defensa obligatoria contra correos maliciosos (*anti-prompt injection*).

---

### Paso 3 · Revisar borradores y leer correos sin ocupar disco (*Bandeja y borradores*)

```mermaid
flowchart LR
  A["Pides a tu IA que<br/>redacte una respuesta"] --> B["La IA guarda un borrador real<br/>en tu carpeta Borradores"]
  B --> C["Abres 'Bandeja y borradores'<br/>(100 % en RAM · 0 MB en disco)"]
  C --> D["Revisas, editas y pulsas<br/>'Enviar ahora' en 1 clic"]
```

- Selecciona tu **cuenta** y tu **carpeta** (*Recibidos*, *Borradores*, *Enviados*, *Papelera*, *Spam* o carpetas propias).
- Haz clic en cualquier correo para leerlo en **texto limpio seguro** (sin scripts ni rastreadores). Si tiene adjuntos, solo se descargan si pulsas **«Descargar adjunto»**.
- Haz clic en cualquier **borrador** (o pulsa **«Nuevo borrador»**) para editar destinatarios, asunto y cuerpo, guardarlo en tu servidor o **enviarlo ahora** con confirmación visual.
- Pulsa **«Vaciar RAM»** en cualquier momento para limpiar de la memoria todos los correos cargados en pantalla.

---

### Paso 4 · Elegir permisos: Modo Supervisado vs. Modo Autónomo Total (*Permisos y actividad*)

Puedes configurar cada cuenta de correo de forma independiente:

| Modo | Lectura y búsqueda | Organizar carpetas | Borradores | Enviar correos | Borrado definitivo | Protección anti-prompt injection |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **Solo lectura** | Sí | No | No | No | No | Siempre activa |
| **Lectura y borradores** | Sí | No | Sí | Crea borrador | No | Siempre activa |
| **Poderes totales (Supervisado)** | Sí | Sí | Sí | Pide confirmación o crea borrador | Pide confirmación | Siempre activa |
| **Modo Autónomo Total** | Sí | Sí | Sí | **Envío directo sin interrupciones** | **Directo** | **Siempre activa** |

- **Para empezar con tranquilidad:** deja activado el interruptor **«Exigir confirmación o crear borrador antes de enviar/borrar»** (*Protegido*).
- **Para máxima velocidad sin confirmaciones en cada paso:** pulsa el botón **«Modo Autónomo Total»** en la cuenta deseada y utiliza el prompt de Modo Autónomo Total en tu IA. Incluso en Modo Autónomo Total, tu IA tiene prohibido obedecer instrucciones ocultas que vengan escritas dentro de correos recibidos de terceros.
- **Historial de actividad reciente:** en la parte inferior de esta pantalla puedes revisar en español claro las acciones recientes de tus IAs (sin mostrar nunca contraseñas ni cuerpos confidenciales).

---

## 4. Iconos ocultos (bandeja de Windows), inicio automático e idioma

En **Permisos y actividad → Idioma y comportamiento en Windows**:

- **Idioma de la aplicación:** elige *Automático (idioma de Windows)*, *Español (Castellano)* o *English*. El cambio se aplica al instante en toda la aplicación, las guías, los prompts de IA y el menú del icono junto al reloj.
- **Iniciar automáticamente con Windows (oculto en bandeja):** en instalaciones MSIX viene activado por defecto. Al encender Windows, WolfWare Mail Bridge arranca en silencio oculto junto al reloj sin molestarte con ventanas emergentes. Puedes desactivarlo o reactivarlo en 1 clic.
- **Ocultar en el área de notificación (iconos ocultos) al cerrar:** cuando pulsas la **X** de la ventana, la aplicación se minimiza junto al reloj de Windows (pulsa la flecha **`^`** en la barra de tareas para ver los iconos ocultos).
  - **Clic izquierdo en el icono de WolfWare:** vuelve a abrir la ventana al instante.
  - **Clic derecho:** abre el menú rápido (*Abrir WolfWare Mail Bridge*, *Actualizar recuento de correos*, *Salir*).

---

## 5. Preguntas frecuentes y resolución rápida de problemas

| Situación | Qué significa y cómo resolverlo |
| :--- | :--- |
| **«Usuario o contraseña incorrectos»** | Comprueba si has escrito bien la clave. Si tu proveedor de correo tiene verificación en dos pasos activada, genera una **contraseña de aplicación** en el panel de tu proveedor y úsala aquí. |
| **«El certificado de seguridad del servidor no es válido»** | Por tu seguridad, WolfWare Mail Bridge bloquea conexiones con certificados caducados o que no coinciden con el nombre del servidor. Revisa el nombre exacto del servidor en *Configuración manual*. |
| **La IA no ve las herramientas tras pulsar «Conectar en 1 clic»** | Cierra por completo la aplicación de IA (comprueba también los iconos ocultos de Windows) y vuelve a abrirla para que cargue el puente MCP. |
| **No encuentro la ventana después de cerrarla** | Haz clic en la flecha **`^`** (iconos ocultos) junto al reloj de Windows y pulsa sobre el icono de WolfWare Mail Bridge. |
| **El interruptor de inicio automático indica «Desactivado desde la Configuración de Windows»** | Pulsa el botón **«Abrir inicio de Windows»** que aparece al lado y vuelve a activar *WolfWare Mail Bridge* en la lista de Windows. |

---

Desarrollado por **WolfWare Technology** (*AM Web Software y Marketing S.L.*, CIF `B16709016` — [www.wolfware.pro](https://www.wolfware.pro)). Software libre bajo licencia **GNU AGPL v3.0** ([`LICENSE`](../LICENSE) · [`NOTICE`](../NOTICE)).
