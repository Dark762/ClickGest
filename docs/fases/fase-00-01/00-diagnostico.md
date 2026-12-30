# Diagnóstico y matriz de brechas

Fecha: 2026-12-13. Rama: `develop`. Base: commit `ba48b10` más los cambios de esta iteración.

Este documento refleja el estado **verificado en código**, no la intención del producto.
Se actualizará al cerrar cada fase.

## Resumen ejecutivo

ClickGest tiene una base modular correcta (.NET 10, ASP.NET Core, Blazor/MudBlazor, MAUI,
PostgreSQL/Dapper, MediatR, Aspire), pero los fundamentos SaaS estaban incompletos:
credenciales versionadas, onboarding sin rol propietario, auditoría con identificadores
vacíos y otra conexión, ausencia de autenticación y de contexto de tenant.

Este corte corrige configuración, onboarding, auditoría, errores, Dockerfile y CI. La
autenticación y el aislamiento multi-tenant siguen siendo el siguiente bloque crítico.

## Matriz de brechas

| Área | Estado | Evidencia | Riesgo | Acción |
| --- | --- | --- | --- | --- |
| Secretos en configuración | Corregido en este corte | `ClickGest.Shared/appsettings.global.json`, `ClickGest.API/appsettings.json`, `ClickGest.AppHost/appsettings*.json` contenían contraseñas; ahora usan `CHANGE_ME` y User Secrets | Crítico: filtración de credenciales | Rotar credenciales reales; CI ejecuta `scripts/security/check-secrets.ps1` |
| Onboarding con rol propietario | Corregido y verificado | `CreateCustomerCommandHandler` crea `RoleNames.Owner` y asigna `TenantUser.RoleId`; prueba real contra PostgreSQL aislado | Alto: tenant sin administrador | Falta convertir la verificación manual en test de integración |
| Wiring de PostgreSQL en la API | Corregido | `services.AddNpgsqlDataSource("clickgest")` enlazaba con la sobrecarga de `Npgsql.DependencyInjection`, que interpreta el argumento como cadena literal; ahora `builder.AddNpgsqlDataSource("clickgest")` resuelve `ConnectionStrings:clickgest` | Crítico: onboarding devolvía 500 | Verificado con AppHost y health check `PostgreSql` |
| SQL de alta de clientes | Corregido | El `INSERT` de `CustomerRepository` tenía un `;` antes de `RETURNING` y generaba un segundo statement inválido | Crítico: onboarding devolvía 500 | Verificado: `201` en alta y `409` en duplicado |
| Integridad transaccional | Corregido | `UnitOfWork` es el único responsable de `Commit`/`Rollback`; repositorios ya no revierten ni publican eventos | Alto: datos huérfanos | Tests unitarios de rollback; falta prueba real con PostgreSQL |
| Auditoría del onboarding | Corregido | Cinco `AuditLog` (`Customer`, `Tenant`, `User`, `Role`, `TenantUser`) con IDs reales, misma transacción y sin hash de contraseña | Alto: trazabilidad falsa | Añadir pruebas de integración de auditoría |
| Autenticación real | Ausente | `App/App.Shared/Pages/Public/Login.razor` solo muestra un título; no hay JWT, cookies ni middleware de autenticación | Crítico | Siguiente slice: login/logout, JWT, revocación y claims |
| Contexto de tenant en servidor | Ausente | No existe middleware/servicio de tenant; los repositorios reciben IDs del comando | Crítico: fuga entre tenants | Resolver tenant desde identidad/membresía y exigirlo en repositorios |
| Aislamiento en repositorios | Parcial | Repositorios Dapper no filtran por `tenant_id`; `IGenericRepository` es global | Crítico | Repositorios con ámbito de tenant + restricciones compuestas + tests A/B |
| RBAC y permisos | Parcial | Tablas `roles`, `permissions`, `role_permissions`, `tenant_users`; sin políticas de autorización | Alto | Implementar permisos y políticas en API/casos de uso |
| Endpoint `GET /api/Customers/{id}` | Provisional | `CustomersController.GetById` devuelve `Ok()` sin datos | Medio: contrato engañoso | Implementar query o retirar la ruta de la exposición |
| CORS | Permisivo | `Program.cs` usa `AllowAnyOrigin` para todos los entornos | Medio | Configurar orígenes por entorno |
| Migraciones | Parcial | `DB.SQL` es destructivo; se añadió `0001_roles_tenant_name_unique.sql` | Alto | Adoptar herramienta de migraciones y tabla de versiones |
| Dockerfile | Corregido | Copiaba solo `ClickGest.API.csproj` antes del restore | Medio: build de imagen roto | Validar build de imagen en CI de infraestructura |
| CI | Añadido | `.github/workflows/ci.yml` compila API, ejecuta tests unitarios y escanea secretos | Medio | Añadir PostgreSQL de servicio para integración |
| Tests de integración | Bloqueados | `ClickGest.Infrastructure.IntegrationTests` está vacío y sin referencias | Alto | Configurar PostgreSQL aislado/Testcontainers |
| Tests funcionales | Bloqueados | `ClickGest.WebAPI.FunctionalTests` solo referencia Application | Alto | Añadir `WebApplicationFactory` cuando exista auth |
| MAUI | Parcial | `ClickGest.App.Native` compila para Windows y Android (`net10.0-android`) sin errores; integración en AppHost opt-in y `ApiBaseUrl` inyectada; ejecución no verificada por falta de emuladores | Medio | Validar ejecución en Windows/Android; iOS/MacCatalyst requieren macOS |
| Dependencias de `Shared` | Corregido | `ClickGest.Shared` referenciaba `Microsoft.AspNetCore.Mvc.Core/Abstractions` 2.3.9 solo por `BaseController`, arrastrando ASP.NET Core 2.3 y `WebUtilities` vulnerable | Medio | `BaseController` se movió a la API y se eliminaron MVC/Newtonsoft de `Shared` |
| Vulnerabilidad de paquetes | Corregido en este corte | Aspire 13.6.5 (CVE-2026-118740), `Microsoft.AspNetCore.OpenApi` 10.0.16 (`Microsoft.OpenApi` >= 2.13), `System.Security.Cryptography.Pkcs` 9.0.23 y componentes WebAssembly 10.0.16; el build del AppHost queda sin `NU1902`/`NU1903` | Medio | Revisar advisories en cada actualización |
| Dev tunnels / observabilidad | Mitigado | El AppHost ya no crea un dev tunnel anónimo; MAUI y dev tunnels son opt-in con `ClickGest:Maui:EnableAndroidEmulator` y `ClickGest:Maui:EnableDevTunnels` | Medio | Proteger paneles Seq/health fuera de desarrollo |
| Landing comercial | Parcial | `App/App.Shared/Pages/Public/Home.razor` es una landing; precios/planes no se leen de configuración | Medio | Externalizar planes y precios (Fase 4) |

## Verificación ejecutada

| Comprobación | Resultado |
| --- | --- |
| `dotnet build ClickGest.AppHost/ClickGest.AppHost.csproj` (Debug y Release) | Correcto: 0 errores; `NU1902`/`NU1903` resueltos. Persisten 4 warnings preexistentes de MudBlazor en `Home.razor` |
| `dotnet test ClickGest.Application.UnitTests/ClickGest.Application.UnitTests.csproj -c Release` | Correcto: 4 tests superados, 0 fallos |
| `scripts/security/check-secrets.ps1` | Correcto: 160 archivos versionados, 0 hallazgos |
| Arranque real del AppHost | Dashboard `https://localhost:17127`; API `/health` Healthy (incluye `PostgreSql`); web `200` |
| Onboarding real (API + PostgreSQL aislado 55432) | `201` + Guid; duplicado `409`; 1 cliente, tenant, usuario, rol `Owner`, membresía y 5 auditorías con `user_id` |
| Build de `ClickGest.App.Native` | Correcto: Windows y Android compilan sin errores; iOS/MacCatalyst requieren macOS |
| MAUI en ejecución | No verificado: sin emuladores Android/iOS disponibles |
| Tests de integración/funcionales automatizados | Pendiente: sin tests implementados |

## Próximo bloque crítico

1. Autenticación y sesión (JWT/cookies, hash BCrypt ya disponible).
2. Contexto de tenant resuelto en servidor desde `TenantUser`.
3. Repositorios con ámbito obligatorio de tenant y pruebas A/B.
4. Integración real con PostgreSQL para transacciones, concurrencia y aislamiento.
