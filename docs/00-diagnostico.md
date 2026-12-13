# Diagnóstico y matriz de brechas

Fecha: 2026-12-13. Rama: `develop`. Base: commit `ab967ce` más los cambios de este corte.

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
| Secretos en configuración | Corregido en este corte | `ClickGest.Shared/appsettings.global.json`, `ClickGest.API/appsettings.json`, `ClickGest.AppHost/appsettings*.json` contenían contraseñas; ahora usan `CHANGE_ME` y User Secrets | Crítico: filtración de credenciales | Rotar credenciales reales; CI ejecuta `scripts/check-secrets.ps1` |
| Onboarding con rol propietario | Corregido | `CreateCustomerCommandHandler` crea `RoleNames.Owner` y asigna `TenantUser.RoleId` | Alto: tenant sin administrador | Cubierto por tests unitarios; falta prueba de integración |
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
| MAUI | No verificado | Requiere workloads y emuladores no disponibles en este entorno | Medio | Validar en máquina con workloads; documentar bloqueo |
| Dependencias de `Shared` | Corregido | `ClickGest.Shared` referenciaba `Microsoft.AspNetCore.Mvc.Core/Abstractions` 2.3.9 solo por `BaseController`, arrastrando ASP.NET Core 2.3 y `WebUtilities` vulnerable | Medio | `BaseController` se movió a la API y se eliminaron MVC/Newtonsoft de `Shared` |
| Vulnerabilidad de paquetes | Abierta | `dotnet build` mantiene `NU1902`/`NU1903` en `Microsoft.OpenApi` 2.0.0 y `System.Security.Cryptography.Pkcs` 9.0.13 | Medio | Evaluar actualización o sustitución de esos paquetes |
| Dev tunnels / observabilidad | Riesgo abierto | `AppHost.cs` expone un dev tunnel anónimo; paneles de Seq/health sin controles por entorno | Alto en producción | Limitar a desarrollo y proteger paneles |
| Landing comercial | Parcial | `App/App.Shared/Pages/Public/Home.razor` es una landing; precios/planes no se leen de configuración | Medio | Externalizar planes y precios (Fase 4) |

## Verificación ejecutada

| Comprobación | Resultado |
| --- | --- |
| `dotnet build ClickGest.API/ClickGest.API.csproj -c Release` | Correcto (0 errores; warnings `NU1902`/`NU1903` de paquetes) |
| `dotnet test ClickGest.Application.UnitTests/ClickGest.Application.UnitTests.csproj -c Release` | Correcto: 4 tests superados, 0 fallos |
| `scripts/check-secrets.ps1` | Correcto: 159 archivos versionados, 0 hallazgos |
| Build de MAUI/AppHost | No verificado por workloads/entorno |
| Tests de integración/funcionales | No ejecutados: sin PostgreSQL de pruebas ni tests implementados |

## Próximo bloque crítico

1. Autenticación y sesión (JWT/cookies, hash BCrypt ya disponible).
2. Contexto de tenant resuelto en servidor desde `TenantUser`.
3. Repositorios con ámbito obligatorio de tenant y pruebas A/B.
4. Integración real con PostgreSQL para transacciones, concurrencia y aislamiento.
