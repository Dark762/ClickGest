# Scripts de ClickGest

Ejecutar desde la raíz con PowerShell 7 (`pwsh`). Los scripts nativos no necesitan Git ni GitHub; los flujos GitHub reutilizan los mismos comandos. No renombramos los scripts existentes para preservar las referencias de CI y documentación.

| Área | Script | Función |
|---|---|---|
| Desarrollo / BD | `postgres-local.ps1` | PostgreSQL de desarrollo |
| Desarrollo / BD | `postgres-backup.ps1` | Copia de seguridad PostgreSQL |
| Seguridad | `check-secrets.ps1` | Revisar secretos versionados (requiere Git) |
| Distribución | `publish-desktop.ps1` | MSIX Windows x64 |
| Distribución | `publish-mobile.ps1` | APK QA / AAB producción |
| Distribución | `publish-all.ps1` | Ambos desde Windows |
| Distribución | `new-windows-appinstaller.ps1` | Descriptor de actualizaciones firmado indirectamente por el MSIX |
| Distribución | `deploy-release.ps1` | Copia explícita al directorio montado del hosting |
| Interno | `native-common.ps1` | Validaciones y metadatos compartidos |

Los binarios se generan bajo `artifacts/Test/<versión>-<build>/` o `artifacts/Production/<versión>-<build>/` (ignorados por Git). No se sobrescriben carpetas de publicación. Para repetir una compilación fallida, seleccionar otro directorio de salida o retirar manualmente la carpeta de salida fallida. 

Consulta [la guía de instaladores](../docs/guias/instaladores-nativos.md) para requisitos, configuración, firma, publicación y pruebas.
