# ClickGest

SaaS de gestión mayorista (ERP B2B) construido sobre .NET 10. El repositorio conserva la
arquitectura existente y evoluciona por vertical slices; el plan completo vive en
[`CLICKGEST_PROMPT_MAESTRO.md`](CLICKGEST_PROMPT_MAESTRO.md).

## Stack

| Capa | Tecnología |
| --- | --- |
| Backend | ASP.NET Core 10, MediatR, FluentValidation |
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
App/App.Mobile/                 Host MAUI Blazor Hybrid
scripts/                        Utilidades de desarrollo y CI
docs/                           Diagnóstico, backlog y ADRs
```

## Requisitos

- .NET SDK 10.
- PostgreSQL 16+ (o un contenedor compatible).
- Opcional: Seq para logs locales.
- Opcional: workloads MAUI para compilar la app móvil (`dotnet workload install maui`).
  La app móvil no se compila en el CI actual.

## Base de datos local aislada (recomendado)

El script `scripts/postgres-local.ps1` crea un clúster PostgreSQL propio en
`.local/postgres` (ignorado por Git), escuchando en el puerto **55432**, sin tocar el
servicio PostgreSQL del sistema:

```powershell
.\scripts\postgres-local.ps1 init    # crea el clúster y aplica DB.SQL + migraciones
.\scripts\postgres-local.ps1 start
.\scripts\postgres-local.ps1 status
.\scripts\postgres-local.ps1 secrets # configura User Secrets de AppHost y API
.\scripts\postgres-local.ps1 stop
```

La contraseña generada se guarda en `.local/postgres/password.txt` (no versionada).
`init` solo actúa sobre ese clúster aislado; `reset` lo recrea desde cero.

## Configuración centralizada por servicio y entorno

Los valores versionados viven en [`ClickGest.Shared/Configuration`](ClickGest.Shared/Configuration).
Cada servicio servidor carga solo `Global` y su carpeta: `API`, `Web`,
`AppHost` o `Watchdog`. Las aplicaciones WebAssembly y MAUI no reciben esos archivos.

Para configurar el desarrollo local sin depender de User Secrets, copia las plantillas
**solo si los archivos privados todavía no existen**, desde la raíz de la solución:

```powershell
$root = "ClickGest.Shared/Configuration"
foreach ($area in @("API", "AppHost")) {
    $destination = "$root/$area/appsettings.Private.json"
    if (-not (Test-Path $destination)) {
        Copy-Item "$root/$area/appsettings.Private.Example.json" $destination
    }
}
```

Edita los archivos privados de API y AppHost con la conexión real a PostgreSQL. La API
requiere además una clave JWT aleatoria de al menos 32 bytes. Puedes generarla con
`RandomNumberGenerator` (no reutilices el valor `CHANGE_ME` de la plantilla). Si usas
Aspire, AppHost inyecta la conexión PostgreSQL en API; la conexión de API permite
ejecutarla también sin Aspire. Los archivos privados de cada servicio son ignorados
por Git y nunca se copian al publicar.

Los User Secrets existentes y las variables de entorno siguen siendo compatibles y
tienen prioridad sobre los archivos JSON. El comando opcional
`scripts/postgres-local.ps1 secrets` conserva su comportamiento anterior.
Para la guía de despliegue y orden de precedencia, consulta
[`docs/03-configuracion-centralizada.md`](docs/03-configuracion-centralizada.md).

> **Credenciales expuestas históricamente:** si alguna contraseña real estuvo en archivos
> versionados, debe rotarse en PostgreSQL. No se reescribe el historial Git sin
> autorización del propietario.

## Base de datos

`ClickGest.Infrastructure/Scripts/Postgres/DB.SQL` es un **bootstrap destructivo** para
bases desechables: contiene `DROP TABLE`/`DROP TYPE`. No lo ejecutes contra datos
existentes. El comando `init` de `scripts/postgres-local.ps1` lo aplica únicamente sobre el
clúster aislado y después ejecuta las migraciones incrementales en orden.

Las migraciones incrementales e idempotentes están en
`ClickGest.Infrastructure/Scripts/Postgres/Migrations/`. Para aplicarlas manualmente:

```powershell
& 'C:\Program Files\PostgreSQL\17\bin\psql.exe' `
    -h localhost -p 55432 -U clickgest -d clickgest `
    -f ClickGest.Infrastructure/Scripts/Postgres/Migrations/0001_roles_tenant_name_unique.sql
```

Detalle y rollback: [`Migrations/README.md`](ClickGest.Infrastructure/Scripts/Postgres/Migrations/README.md).

## Build y tests

```powershell
dotnet restore ClickGest.API/ClickGest.API.csproj
dotnet build ClickGest.API/ClickGest.API.csproj -c Release
dotnet build ClickGest.AppHost/ClickGest.AppHost.csproj -c Release
dotnet test ClickGest.Application.UnitTests/ClickGest.Application.UnitTests.csproj -c Release
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\check-secrets.ps1
```

El CI de GitHub Actions ejecuta build del backend, tests unitarios y el escaneo de
secretos. Los tests de integración y funcionales todavía no tienen infraestructura de
PostgreSQL y no se ejecutan.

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

### Verificación rápida del onboarding

```powershell
$body = @{
    fullName = 'Cliente Demo'; taxId = 'B12345678'; documentTypeId = 'CIF'
    contactEmail = 'demo@example.com'; commercialName = 'Demo SL'
    userFullName = 'Owner Demo'; userEmail = 'owner@example.com'; password = 'Password123!'
    taxIdTenant = 'T12345678'; legalName = 'Demo SL'; address = 'Calle 1'; countryId = 'ES'
} | ConvertTo-Json

Invoke-RestMethod -Method Post -Uri 'http://localhost:5073/api/Customers' `
    -ContentType 'application/json' -Body $body
```

La primera llamada devuelve `201` con el `Guid` del cliente y crea cliente, tenant, usuario,
rol `Owner`, membresía y cinco registros de auditoría. Repetir el mismo `taxId` devuelve
`409`.

## Estado de la Fase 0/1

Implementado en este corte:

- Configuración versionada sin secretos, plantillas y escaneo en CI.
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

Ver [`docs/00-diagnostico.md`](docs/00-diagnostico.md) y
[`docs/01-backlog-fase-0-1.md`](docs/01-backlog-fase-0-1.md).

## Documentación

- [Diagnóstico y matriz de brechas](docs/00-diagnostico.md)
- [Backlog Fase 0/1](docs/01-backlog-fase-0-1.md)
- [ADR 0001: stack](docs/adr/0001-stack.md)
- [ADR 0002: identidad](docs/adr/0002-identity.md)
- [ADR 0003: tenancy](docs/adr/0003-tenancy.md)

## Cierre técnico de fase 1 (rama de revisión)

La fase 1 incluye login, selección de empresa, renovación y cierre de sesión; control de acceso por
permisos y ámbito tenant; alta/revocación de miembros, roles e invitaciones; panel de operador SaaS
separado; verificación de correo y recuperación mediante código de uso único; migraciones 0005/0006.
La interfaz web usa Blazor Interactive Server para mantener el token en memoria del circuito, no en
almacenamiento del navegador. Al recargar la página se requiere iniciar sesión; MAUI conserva únicamente
el refresh token en SecureStorage. Validar el uso real por plataforma antes de publicar.

Configure una clave JWT aleatoria de 32 bytes o más (no reutilizar los placeholders):
`Authentication__Jwt__SigningKey` mediante entorno o User Secrets de ClickGest.API.
Aplique a una base **existente** las migraciones SQL 0001 a 0006 en orden; nunca DB.SQL contra datos reales.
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
al suspender una empresa. El portal de administración no es accesible a un Owner por defecto.

El envío de códigos requiere un servidor SMTP configurado y TLS:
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

Ver [cierre fase 1 y criterios](docs/02-cierre-fase-1.md). Los documentos de diagnóstico previos
reflejan sus respectivos cortes históricos, no el estado nuevo.

## Apariencia y estrategia offline

Consulta [diseño, persistencia y alcance offline](docs/04-apariencia-y-offline.md). La migración 0008 añade preferencias independientes para web/móvil/escritorio. No reemplaza las migraciones anteriores. El soporte offline de negocio debe implementarse por módulo con sincronización y seguridad explícitas.
