## WolfWare Mail Bridge — Pull Request

### Resumen del cambio
<!-- Describe brevemente el problema que resuelve o la mejora que introduce este Pull Request -->

### Tipo de cambio (Conventional Commits)
- [ ] `feat`: Nueva funcionalidad
- [ ] `fix`: Corrección de error
- [ ] `refactor`: Refactorización sin cambio de comportamiento
- [ ] `perf`: Mejora de rendimiento o tamaño de paquete
- [ ] `test`: Nuevos tests o mejora de cobertura
- [ ] `docs`: Documentación o `CHANGELOG.md`
- [ ] `ci` / `chore`: Mantenimiento, dependencias o workflows

### Lista de verificación
- [ ] **Compilación y pruebas (`windows-latest`):** compila en `Release` con 0 warnings (`TreatWarningsAsErrors=true`), todos los tests `xunit.v3` pasan sin skips y `dotnet package list --vulnerable` está limpio.
- [ ] **Arquitectura limpia:** cambios cohesivos respetando la separación entre `Core`, `McpServer` y `App` (ver [`docs/ARCHITECTURE.md`](../docs/ARCHITECTURE.md)), sin `catch {}` vacíos ni `#pragma warning disable`.
- [ ] **Seguridad *fail-closed*:** cero contraseñas en texto plano, TLS estricto, validación de rutas y saneamiento de logs (`LogScrubber`).
- [ ] **WinUI 3 nativo y accesibilidad:** cero WebView/HTML/CSS en UI, compatibilidad con Modo Claro, Oscuro, Alto Contraste y teclado (`AutomationProperties`).
- [ ] **Bilingüe y agnóstico de proveedor:** textos claros de negocio sincronizados en `BridgeResources.resx` y `BridgeResources.es.resx`, cero referencias a dominios/clientes reales y [`CHANGELOG.md`](../CHANGELOG.md) actualizado si aplica.
