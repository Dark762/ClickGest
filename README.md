# ClickGest

SaaS de gestión mayorista (ERP B2B) construido sobre .NET 11. El repositorio conserva la
arquitectura existente y evoluciona por vertical slices; el plan completo vive en
[especificación maestra de ClickGest](docs/CLICKGEST_PROMPT_MAESTRO.md).

## Stack

| Capa | Tecnología |
| --- | --- |
| Backend | ASP.NET Core 11, MediatR, FluentValidation |
| Persistencia | PostgreSQL, Npgsql, Dapper |
| UI | Blazor + MudBlazor (Web y MAUI Blazor Hybrid) |
| Orquestación local | .NET Aspire |
| Tests | xUnit, FluentAssertions, Moq |

## Estructura

```text
ClickGest.API/                  API REST, OpenAPI/Scalar y manejo global de errores
ClickGest.Application/          Casos de uso, validación y orquestación
ClickGest.Domain/               Entidades, invariantes, errores e interfaces
ClickGest.Infrastructure/       Dapper, PostgreSQL, transacciones y auditoría
ClickGest.Shared/               Contratos transversales y configuración compartida
ClickGest.AppHost/              Orquestación Aspire (API, web, MAUI)
ClickGest.ServiceDefaults/      Telemetría, health checks y resiliencia
ClickGest.Watchdog/             Panel de health checks
App/App.Shared/                 Componentes Blazor/MudBlazor compartidos
App/App.Web/                    Host web Blazor
App/ClickGest.App.Native/       Host MAUI Blazor Hybrid (móvil y escritorio)
scripts/                        Herramientas por responsabilidad
  database/                     PostgreSQL local y copias
  security/                     Escaneo de secretos
  native/                       Compilación y distribución MAUI
docs/                           Especificación, fases, guías, PostgreSQL y ADRs
```

## Requisitos

- .NET SDK 11 (11.0.100 o posterior de la rama 11.0, seleccionado por `global.json`). No requiere desinstalar SDK anteriores.
- PostgreSQL 16+ (o un contenedor compatible).
- Opcional: Seq para logs locales.
- Opcional: workloads MAUI 11 para compilar `ClickGest.App.Native`; ejecutar desde la raíz con el SDK seleccionado (`dotnet workload install maui-windows maui-android` en Windows, `maui-android` en Linux; Apple requiere macOS).
  El CI de servidor sigue separado de [los instaladores nativos de prueba](docs/guias/instaladores-nativos.md).

## Base de datos local aislada (recomendado)

El script `scripts/database/postgres-local.ps1` crea un clúster PostgreSQL propio en
`.local/postgres` (ignorado por Git), escuchando en el puerto **55432**, sin tocar el
servicio PostgreSQL del sistema:

```powershell
.\scripts\database\postgres-local.ps1 init    # crea el clúster y aplica DB.SQL + migraciones
.\scripts\database\postgres-local.ps1 start
.\scripts\database\postgres-local.ps1 status
.\scripts\database\postgres-local.ps1 settings # configura User Secrets de AppHost y API
.\scripts\database\postgres-local.ps1 stop
```

La contraseña generada se guarda en `.local/postgres/password.txt` (no versionada).
`settings` (alias `secrets`) configura la conexión y una clave JWT en User Secrets de los proyectos servidor, sin modificar JSON versionados.
`init` solo actúa sobre ese clúster aislado; `reset` lo recrea desde cero.

## Configuración centralizada por servicio y entorno

Los valores versionados viven en [`ClickGest.Shared/Configuration`](ClickGest.Shared/Configuration).
Cada servicio servidor carga solo `Global` y su carpeta: `API`, `Web`,
`AppHost` o `Watchdog`. Las aplicaciones WebAssembly y MAUI no reciben esos archivos.

Todos los ajustes disponibles se declaran en los `appsettings.json` habituales de cada área.
Usa `appsettings.Development.json`, `appsettings.Staging.json` y
`appsettings.Production.json` para los valores de cada entorno.
No se usan plantillas ni archivos `appsettings.Private.json`.

La conexión de PostgreSQL, clave JWT y credenciales SMTP se proporcionan mediante
User Secrets en Development o variables de entorno protegidas en despliegue. Los JSON
homologados mantienen su esquema y valores no sensibles. `scripts/database/postgres-local.ps1 settings`
configura el clúster aislado sin imprimir secretos. Para una BD propia configura
`ConnectionStrings:clickgest` en los proyectos API y AppHost, y
`Authentication:Jwt:SigningKey` solo en API. Mailpit puede usar localhost:1025 sin TLS
en Development; nunca configures una contraseña SMTP real en Git.
El escaneo incluye los archivos homologados.
Consulta [configuración centralizada](docs/guias/configuracion-centralizada.md).

> **Credenciales expuestas históricamente:** si alguna contraseña real estuvo en archivos
> versionados, debe rotarse en PostgreSQL. No se reescribe el historial Git sin
> autorización del propietario.

## Base de datos

`ClickGest.Infrastructure/Scripts/Postgres/DB.SQL` es un **bootstrap destructivo** para
bases desechables: contiene `DROP TABLE`/`DROP TYPE`. No lo ejecutes contra datos
existentes. El comando `init` de `scripts/database/postgres-local.ps1` lo aplica únicamente sobre el
clúster aislado y después ejecuta las migraciones incrementales en orden.

El ejecutor explícito incorpora journal, checksum, bloqueo y transacción por migración.
Con la conexión configurada y una copia de seguridad probada:

```powershell
dotnet run --project ClickGest.API -- --cg-migrate
```

Solo para una base nueva y vacía, `--cg-init-db` inicializa y migra. Nunca ejecutes
DB.SQL ni reset para actualizar datos existentes. Consulta
[validación operativa](docs/fases/fase-00-01/04-validacion-operativa.md) para backup/restore.

Desde la migración 0027, las conexiones administrativas nuevas muestran la hora de España peninsular (`Europe/Madrid`); la API y el migrador mantienen UTC. Reconectar el cliente SQL tras migrar y comprobar con `SHOW TimeZone;`. No se modifican las fechas históricas.

Detalle y rollback: [guía de migraciones PostgreSQL](docs/base-de-datos/migraciones.md).

## Build y tests

Las versiones NuGet se mantienen en `Directory.Packages.props`. Consulta la [guía de mantenimiento de dependencias](docs/guias/mantenimiento-dependencias.md) antes de actualizar paquetes.

```powershell
dotnet restore ClickGest.API/ClickGest.API.csproj
dotnet build ClickGest.API/ClickGest.API.csproj -c Release
dotnet build ClickGest.AppHost/ClickGest.AppHost.csproj -c Release
dotnet test ClickGest.Application.UnitTests/ClickGest.Application.UnitTests.csproj -c Release
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\security\check-secrets.ps1
```

CI compila API, Web, AppHost y Watchdog, publica, ejecuta unitarias, integración PostgreSQL, funcionales HTTP y escaneo de secretos. La compilación de imágenes API/Web se comprueba por separado; MAUI requiere su host y workloads.

## Ejecución

```powershell
# API + web (por defecto)
dotnet run --project ClickGest.AppHost

# Incluir MAUI (requiere workloads; Android requiere un emulador en marcha)
$env:ClickGest__Maui__Enabled = 'true'
$env:ClickGest__Maui__EnableAndroidEmulator = 'true'
$env:ClickGest__Maui__EnableDevTunnels = 'true'   # opcional: expone el endpoint fuera del equipo
dotnet run --project ClickGest.AppHost

# Solo API / solo web
dotnet run --project ClickGest.API
dotnet run --project App/App.Web
```

El AppHost publica las URLs reales en el dashboard. En el entorno local verificado la API
responde en `http://localhost:5073` y la web en `http://localhost:5197` (los puertos pueden
variar). En `Development` la API usa HTTP y expone OpenAPI/Scalar en `/docs`, health checks
en `/health` y `/alive`.

### Cliente nativo (móvil y escritorio)

El único proyecto MAUI Blazor Hybrid es
`App/ClickGest.App.Native/ClickGest.App.Native.csproj`. En Visual Studio, seleccionarlo
como proyecto de inicio y elegir Windows Machine para escritorio Windows; en macOS,
usar MacCatalyst. Android e iOS siguen en este mismo proyecto. El AppHost ofrece el
recurso opcional `app-native` y la configuración `ClickGest:Maui` no cambia.
Mantener API y PostgreSQL disponibles para operaciones conectadas.

`ApplicationTitle=ClickGest` y `ApplicationId=com.clickgest.mobile` se conservan,
así como las claves de SecureStorage y el diario local. El nombre del ejecutable/ensamblado
cambia con el proyecto; realizar pruebas de inicio y de recuperación de sesión y diario
en los dispositivos existentes antes de distribuir. Windows permanece sin empaquetar en ejecución habitual (`WindowsPackageType=None`).
El flujo independiente [Native test installers](docs/guias/instaladores-nativos.md)
genera MSIX x64 y APK de prueba con identidad aislada y firma temporal;
la API de desarrollo se alcanza por loopback (ADB reverse en Android). No es una
versión de tienda ni incluye actualizaciones automáticas. Los TFM no cambian.

### Registro progresivo

Usa /register (también /customers/create). Configura SMTP, aplica 0009 y verifica el código recibido. La sesión inicial permite completar el perfil y configurar el negocio; el endpoint antiguo POST /api/Customers está retirado. Ver [registro progresivo](docs/guias/registro-progresivo.md).

## Estado de la Fase 0/1

Implementado en este corte:

- Configuración centralizada homologada (API/AppHost con valores de desarrollo y
  escaneo de secretos ajustado en CI).
- Onboarding transaccional con rol `Owner`, membresía y cinco registros de auditoría
  usando la misma conexión/transacción.
- Errores de validación y de PostgreSQL mapeados a `ProblemDetails` sin filtrar detalles.
- Dockerfile corregido para restore/build/publish modular.
- Primera migración incremental y solución portable (rutas relativas).
- AppHost actualizado a Aspire 13.6.5, con API + web por defecto y MAUI opt-in; arranque
  real verificado (dashboard, API, web y health check de PostgreSQL).
- Corregidos el wiring de `Aspire.Npgsql` (el nombre de la conexión se interpretaba como
  cadena literal) y un `;` espurio en el `INSERT ... RETURNING` de clientes.

Pendiente y priorizado:

- Autenticación real (login/logout, JWT, revocación) y contexto de tenant en servidor.
- Aislamiento multi-tenant en repositorios y pruebas A/B.
- Tests de integración con PostgreSQL aislado.
- Sustituir el `GET /api/Customers/{id}` provisional que hoy devuelve `200` vacío.
- Restringir CORS y dev tunnels por entorno.

Ver [diagnóstico](docs/fases/fase-00-01/00-diagnostico.md) y
[backlog Fase 0/1](docs/fases/fase-00-01/01-backlog.md).

## Documentación

Consulta el [índice de documentación](docs/README.md) para localizar la especificación maestra, el seguimiento por fases, las guías técnicas, las migraciones y las decisiones de arquitectura.

- [Diagnóstico y matriz de brechas](docs/fases/fase-00-01/00-diagnostico.md)
- [Backlog Fase 0/1](docs/fases/fase-00-01/01-backlog.md)
- [ADR 0001: stack](docs/adr/0001-stack.md)
- [ADR 0002: identidad](docs/adr/0002-identity.md)
- [ADR 0003: tenancy](docs/adr/0003-tenancy.md)
- [ADR 0004: migraciones](docs/adr/0004-migraciones.md)

## Cierre técnico de fase 1 (rama de revisión)

La fase 1 incluye login, selección de empresa, renovación y cierre de sesión; control de acceso por
permisos y ámbito tenant; alta/revocación de miembros, roles e invitaciones; panel de operador SaaS
separado; verificación de correo y recuperación mediante enlace de un solo uso; migraciones 0005/0006.
La interfaz web usa Blazor Interactive Server y un registro de sesiones en memoria del servidor. Una cookie
HttpOnly/Secure de sesión identifica el registro; nunca contiene JWT ni refresh tokens. La sesión se restaura
al recargar la página, comparte la rotación de tokens entre pestañas y caduca como máximo al vencimiento
original del refresh token. Reiniciar el host invalida estas sesiones; para múltiples réplicas se requiere un
registro compartido con coordinación de la rotación. MAUI conserva el refresh token en SecureStorage.
Validar el uso real por plataforma antes de publicar.

Configure una clave JWT aleatoria de 32 bytes o más (no reutilizar los placeholders):
`Authentication:Jwt:SigningKey` mediante entorno o User Secrets del proyecto ClickGest.API (por ejemplo, con `scripts/database/postgres-local.ps1 settings`).
Aplica `--cg-migrate` a una copia representativa de una base existente y verifica antes de hacerlo sobre datos reales.
Si hay emails históricos que colisionan por mayúsculas/espacios, resolverlos antes de 0005; la migración
fallará sin borrar información.

Para un operador SaaS, aprovisione explícitamente una identidad interna operativa:
```sql
INSERT INTO Security.platform_admins(user_id)
SELECT id FROM Security.users WHERE email='operador@example.com' AND is_active
ON CONFLICT DO NOTHING;
```
Verifique la identidad antes de conceder acceso; no otorgue este rol durante el registro público.
Mantenga una suscripción de administración operativa independiente para evitar bloquear al operador
al suspender una empresa. El portal de administración no es accesible a un Owner por defecto. La tarjeta del panel y la ruta de Web/MAUI se autorizan mediante `GET /api/platform/access` (204 para operador; 403 para un usuario autenticado sin acceso), usando la misma política `platform.admin` que protege los endpoints SaaS. Sin confirmación del servidor, el módulo queda oculto; los permisos de empresa son independientes y no conceden acceso de plataforma.

La recuperación de contraseña envía un enlace de un solo uso que abre `/account/reset` en la web. Configura `Mail:PublicWebUrl` (o `Mail__PublicWebUrl`) con la URL HTTPS pública de la aplicación web, no la URL de la API. En Development se configura `https://localhost:7226` para Mailpit. En dispositivos físicos, la URL debe ser accesible desde el navegador del dispositivo. El enlace caduca en 30 minutos y no se debe compartir. La solicitud y confirmación requieren conexión con el servidor.

El envío de códigos y enlaces requiere un servidor SMTP configurado y TLS:
`Mail__Host`, `Mail__Port` (587), `Mail__From`, `Mail__Username`, `Mail__Password` (secreto).
Sin configuración, no se emite ningún código por pantalla ni en respuestas anónimas. Después de validar
entrega real, habilite `Authentication__RequireVerifiedEmail=true` para exigir verificación en login,
refresh y peticiones autenticadas. Las invitaciones generan un código una sola vez para que el Owner lo
entregue por un canal privado. Los tokens de cuenta e invitación se almacenan mediante hash; nunca
se registran sus valores.

Las pruebas de integración/HTTP crean bases desechables de nombre aleatorio en un **servidor PostgreSQL
local de pruebas**; requieren `CLICKGEST_TEST_CONNECTION` apuntando a la base postgres con permiso de
crear bases. No proporcionar credenciales de producción. La CI usa PostgreSQL aislado; compila API y
Blazor y ejecuta pruebas unitarias, integración y funcionales. Verificar resultados del pipeline y
smoke tests MAUI en dispositivos antes de cerrar la fase.

Ver [cierre fase 1 y criterios](docs/fases/fase-00-01/03-revision-cierre.md). Los documentos de diagnóstico previos
reflejan sus respectivos cortes históricos, no el estado nuevo.

## Apariencia y estrategia offline

Consulta [diseño, persistencia y alcance offline](docs/guias/apariencia-y-offline.md). La migración 0008 añade preferencias independientes para web/móvil/escritorio. No reemplaza las migraciones anteriores. El soporte offline de negocio debe implementarse por módulo con sincronización y seguridad explícitas.

### Acceso y distribución por plataforma

La web ofrece registro, suscripciones y el apartado autenticado **Descargar aplicaciones**. Windows y Android iniciarán directamente en el login, restaurando la sesión cuando sea válida. La distribución y configuración de Windows, la prueba privada de Android y las restricciones por canal se detallan en [Instaladores nativos](docs/guias/instaladores-nativos.md). Google Play queda pendiente.
