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

## Configuración local sin secretos

Los `appsettings*.json` versionados solo contienen placeholders (`CHANGE_ME`). La cadena
real se configura con User Secrets o variables de entorno. `secrets` ejecuta:

```powershell
$dbPassword = (Get-Content .local/postgres/password.txt -Raw).Trim()
$cs = "Host=localhost;Port=55432;Database=clickgest;Username=clickgest;Password=${dbPassword}"

dotnet user-secrets set "ConnectionStrings:clickgest" $cs --project ClickGest.AppHost
dotnet user-secrets set "ConnectionStrings:clickgest" $cs --project ClickGest.API
```

El AppHost inyecta la cadena en la API; el secreto de `ClickGest.API` permite ejecutar la
API de forma independiente. Alternativa por entorno (CI, contenedores, servidor):

```powershell
$env:ConnectionStrings__clickgest = "Host=localhost;Database=clickgest;Username=postgres;Password=CHANGE_ME"
```

`ClickGest.Shared/appsettings.global.json` se copia a todos los builds y se carga al
final, por eso **no contiene la cadena `clickgest`**: así User Secrets y las variables de
entorno pueden sobrescribirla.

Las plantillas inocuas están en:

- [`ClickGest.API/appsettings.Example.json`](ClickGest.API/appsettings.Example.json)
- [`ClickGest.AppHost/appsettings.Example.json`](ClickGest.AppHost/appsettings.Example.json)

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
