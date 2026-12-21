# Guía para Contribuir a WolfWare Mail Bridge

¡Gracias por tu interés en mejorar **WolfWare Mail Bridge**! Los **Issues** (reportes de errores, compatibilidad con proveedores de correo, sugerencias de mejora o nuevas funcionalidades) y los **Pull Requests** de la comunidad son muy bienvenidos.

> Antes de empezar, te recomendamos leer la guía técnica [`docs/ARCHITECTURE.md`](./docs/ARCHITECTURE.md) (y el contexto estructurado en [`.ai/context.md`](./.ai/context.md) / [`.github/copilot-instructions.md`](./.github/copilot-instructions.md) si trabajas con asistentes de código) para conocer la estructura de proyectos, invariantes de seguridad y comandos de compilación.

---

## Cómo abrir un Issue

- Usa la pestaña **Issues** de GitHub para reportar bugs, proponer integraciones de clientes MCP o sugerir mejoras de experiencia de usuario.
- Incluye tu versión de Windows, versión de la aplicación (`MSIX` o `Portable`, `x64` o `ARM64`) y los pasos para reproducir el problema (**nunca compartas contraseñas ni credenciales reales**).
- *Nota:* únicamente las **vulnerabilidades de seguridad explotables** deben notificarse en privado siguiendo [`SECURITY.md`](./SECURITY.md).

---

## Cómo enviar un Pull Request

1. Haz *fork* del repositorio y crea una rama descriptiva desde `main` (por ejemplo: `feat/add-ai-client` o `fix/imap-special-use`).
2. Consulta [`docs/ARCHITECTURE.md`](./docs/ARCHITECTURE.md) y respeta los estándares técnicos del proyecto:
   - **Cero advertencias:** la solución compila con `TreatWarningsAsErrors=true`, `Nullable=enable` y `AnalysisLevel=latest-recommended`.
   - **100 % agnóstico de proveedor:** nunca incluyas dominios reales de clientes, credenciales ni casos acoplados a un único proveedor (usa dominios RFC 2606 en los tests).
   - **Seguridad *fail-closed*:** cero contraseñas en texto plano (solo Windows DPAPI `CurrentUser`), validación TLS estricta, protección anti-XXE/SSRF y *path traversal*.
   - **WinUI 3 100 % nativo:** cero `WebView`, cero HTML/CSS para la UI y soporte completo para Modo Claro, Modo Oscuro, Alto Contraste y teclado.
   - **Localización bilingüe ES/EN:** actualiza siempre tanto `BridgeResources.resx` como `BridgeResources.es.resx` con lenguaje claro de negocio para perfiles no técnicos.
   - **Tests reales:** añade pruebas deterministas en `tests/WolfWare.MailBridge.Tests` (sin llamadas a red externa real) que cubran tu cambio.
3. Usa mensajes de commit en formato **Conventional Commits** (`feat:`, `fix:`, `refactor:`, `test:`, `docs:`, `ci:`, `chore:`) y actualiza [`CHANGELOG.md`](./CHANGELOG.md) bajo `## [Unreleased]` cuando proceda.
4. Abre el Pull Request rellenando la plantilla y verifica que el pipeline de CI (`windows-latest`) finalice en verde.

---

## Licencia de las Contribuciones y Certificado de Origen (DCO)

**WolfWare Mail Bridge** se distribuye públicamente bajo **GNU AGPL v3.0 (`AGPL-3.0-only`)** ([`LICENSE`](./LICENSE)) con reserva de marca comercial ([`NOTICE`](./NOTICE)).

Al enviar un Pull Request a este repositorio declaras que:
1. Tu contribución es obra original tuya o cuentas con autorización legal suficiente para aportarla (*Developer Certificate of Origin*).
2. Aceptas que tu contribución se integre y publique bajo **`AGPL-3.0-only`** y autorizas a **AM Web Software y Marketing S.L. (WolfWare Technology)** a incluirla también en distribuciones oficiales y licencias comerciales del proyecto, manteniendo siempre la atribución correspondiente en el historial de Git.

---

## Seguridad

Para reportar una vulnerabilidad de seguridad de forma responsable, consulta [`SECURITY.md`](./SECURITY.md).
