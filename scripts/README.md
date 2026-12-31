# Scripts de ClickGest

Organizados por responsabilidad. Ejecutar los comandos desde la raíz del proyecto. Los scripts nativos requieren PowerShell 7 y no dependen de GitHub; PostgreSQL local conserva compatibilidad con PowerShell 5.1. Las rutas internas se resuelven desde la ubicación de cada script.

```text
scripts/
├── database/
│   ├── postgres-local.ps1
│   └── postgres-backup.ps1
├── security/
│   └── check-secrets.ps1
├── native/
│   ├── build/
│   │   ├── publish-desktop.ps1
│   │   ├── publish-mobile.ps1
│   │   └── publish-all.ps1
│   ├── common/
│   │   └── native-common.ps1
│   └── release/
│       ├── new-windows-appinstaller.ps1
│       └── deploy-release.ps1
└── README.md
```

| Carpeta | Script | Función |
|---|---|---|
| database | `postgres-local.ps1` | PostgreSQL de desarrollo |
| database | `postgres-backup.ps1` | Copia/restauración aislada PostgreSQL |
| security | `check-secrets.ps1` | Revisar secretos versionados (requiere Git) |
| native/build | `publish-desktop.ps1` | MSIX Windows x64 |
| native/build | `publish-mobile.ps1` | APK QA / AAB producción |
| native/build | `publish-all.ps1` | Ambos desde Windows |
| native/common | `native-common.ps1` | Validaciones y metadatos internos (no ejecutar directamente) |
| native/release | `new-windows-appinstaller.ps1` | Descriptor de actualizaciones que referencia el MSIX firmado |
| native/release | `deploy-release.ps1` | Copia explícita al directorio montado del hosting |

## Uso local

```powershell
./scripts/database/postgres-local.ps1 status
./scripts/security/check-secrets.ps1
./scripts/native/build/publish-desktop.ps1 -Version 1.2.0 -BuildNumber 3
./scripts/native/build/publish-mobile.ps1 -Version 1.2.0 -BuildNumber 3
# Alternativa a los dos comandos anteriores:
./scripts/native/build/publish-all.ps1 -Version 1.2.0 -BuildNumber 3
```

Las rutas antiguas de scripts/ ya no existen: actualizar cualquier comando o acceso directo local. No cambia la ubicación de la BD, los datos, las copias ni los artefactos.

Los binarios se generan bajo `artifacts/Test/<versión>-<build>/` o `artifacts/Production/<versión>-<build>/` (ignorados por Git). No se sobrescriben carpetas de publicación. Para repetir una compilación fallida, seleccionar otro directorio de salida o retirar manualmente la carpeta de salida fallida.

Mientras se valida la fase 02 en local, usar Test; no se necesita hosting ni firma comercial. La carpeta native/release se utiliza al preparar la distribución comercial (no ejecuta despliegues por sí sola).

Cada script de `native/build` incluye ayuda integrada (`Get-Help .\scripts\native\build\publish-all.ps1 -Full` desde la raíz; también `-Examples` y `-Parameter`). Consulta la [referencia de parámetros](../docs/guias/instaladores-nativos.md#referencia-de-parámetros-de-los-scripts-de-compilación) y [la guía de instaladores](../docs/guias/instaladores-nativos.md) para requisitos, configuración, firma, publicación y pruebas.
