# Backlog Fase 0/1

Prioridad: `P0` bloquea seguridad o datos; `P1` necesario para cerrar la fase; `P2`
mejora verificable. Estados: `Hecho`, `En curso`, `Pendiente`, `Bloqueado`.

## Fase 0 — Diagnóstico y saneamiento

| ID | Prioridad | Estado | Tarea | Criterio de aceptación |
| --- | --- | --- | --- | --- |
| F0-01 | P0 | Hecho | Sacar secretos de `appsettings*.json` versionados | Solo quedan placeholders; la cadena real se carga por User Secrets o variables de entorno |
| F0-02 | P0 | Hecho | Añadir plantillas inocuas para API y AppHost | `appsettings.Example.json` no contiene credenciales reales |
| F0-03 | P0 | Hecho | Escaneo de secretos reproducible | `scripts/security/check-secrets.ps1` sale con código distinto de 0 ante un hallazgo y no imprime el valor |
| F0-04 | P0 | Hecho | CI de backend | Build de API + tests unitarios + escaneo en cada push/PR a `develop`/`main` |
| F0-05 | P0 | Hecho | Corregir Dockerfile modular | Copia todos los `.csproj` referenciados antes de `restore` |
| F0-06 | P1 | Hecho | Primera migración incremental | `0001_roles_tenant_name_unique.sql` es idempotente y no destructiva |
| F0-07 | P1 | Hecho | Documentar diagnóstico, backlog y ADRs | Documentos enlazados desde el README |
| F0-08 | P0 | Pendiente | Rotar credenciales expuestas | El propietario confirma que las contraseñas antiguas ya no son válidas |
| F0-09 | P2 | Hecho | Evaluar `NU1902`/`NU1903` de `Microsoft.OpenApi` 2.0.0 y `System.Security.Cryptography.Pkcs` 9.0.13 | Actualizados OpenApi 10.0.16 (`Microsoft.OpenApi` >= 2.13), Pkcs 9.0.23, WebAssembly 10.0.16 y Aspire 13.6.5; build sin warnings |
| F0-10 | P1 | Hecho | Eliminar dependencias ASP.NET Core 2.x de `ClickGest.Shared` | `Shared` compila sin warnings y no arrastra `Microsoft.AspNetCore.Mvc.*` 2.3.9 |
| F0-11 | P1 | Hecho | Entorno local reproducible con AppHost y PostgreSQL aislado | API + web arrancan; MAUI opt-in por flags; `scripts/database/postgres-local.ps1` crea/opera el clúster del puerto 55432 |

## Fase 1 — Fundamentos SaaS

### Corte 1: onboarding íntegro y auditoría (cerrado)

| ID | Prioridad | Estado | Tarea | Criterio de aceptación |
| --- | --- | --- | --- | --- |
| F1-01 | P0 | Hecho | Crear rol `Owner` durante el onboarding | `TenantUser.RoleId` apunta al rol del mismo tenant |
| F1-02 | P0 | Hecho | Auditoría en la misma transacción | Cinco registros con IDs de cliente, tenant, usuario, rol y membresía; sin hash de contraseña |
| F1-03 | P0 | Hecho | Reversión única desde `UnitOfWork` | Los repositorios no llaman `Rollback`; el handler revierte una vez |
| F1-04 | P0 | Hecho | Duplicados de email y NIF | Conflicto `409` antes de abrir transacción |
| F1-05 | P0 | Hecho | Errores de PostgreSQL y validación | `ProblemDetails` 400/409 sin stack trace ni detalles internos |
| F1-06 | P1 | En curso | Test de integración del onboarding | Verificación manual completada (201/409, `Owner`, 5 auditorías); falta automatizar con PostgreSQL aislado |
| F1-17 | P0 | Hecho | Verificar el onboarding de punta a punta | AppHost + PostgreSQL aislado: alta `201`, duplicado `409`, una fila por entidad y cinco auditorías con `user_id` |

### Corte 2: autenticación y contexto de tenant (siguiente)

| ID | Prioridad | Estado | Tarea | Criterio de aceptación |
| --- | --- | --- | --- | --- |
| F1-07 | P0 | Pendiente | Login/logout real | Credenciales válidas emiten sesión; inválidas devuelven 401 sin filtrar si el email existe |
| F1-08 | P0 | Pendiente | JWT/cookies y validación | Token firmado, expiración, revocación y almacenamiento seguro por host |
| F1-09 | P0 | Pendiente | Servicio de tenant en servidor | El tenant activo se resuelve desde identidad y `TenantUser`, nunca desde el body |
| F1-10 | P0 | Pendiente | Repositorios con ámbito de tenant | Toda consulta/escritura de negocio incluye `tenant_id` obligatorio |
| F1-11 | P0 | Pendiente | Pruebas de aislamiento A/B | Un usuario de A no puede leer, modificar ni referenciar datos de B por ID/ruta/filtro |
| F1-12 | P0 | Pendiente | Pruebas de integración PostgreSQL | Transacciones, concurrencia, unicidad y aislamiento con base aislada |
| F1-13 | P1 | Pendiente | Autorización RBAC | Políticas/permisos en API y casos de uso; membresía revocada pierde acceso |
| F1-14 | P1 | Pendiente | Reemplazar `GET /api/Customers/{id}` provisional | Query real o ruta retirada de la exposición pública |
| F1-15 | P1 | Pendiente | CORS por entorno | Orígenes mínimos; sin `AllowAnyOrigin` fuera de desarrollo |
| F1-16 | P2 | Pendiente | Herramienta de migraciones | Tabla de versiones, aplicación ordenada y rollback documentado |

## Dependencias

```text
F1-07/F1-08 (auth)
        |
        v
F1-09 (tenant en servidor) --> F1-10 (repos con tenant) --> F1-11 (tests A/B)
                                              |
                                              v
                                   F1-12 (integración PostgreSQL)
                                              |
                                              v
                                   F1-13 (RBAC) --> F1-14/F1-15
```

## Fuera de alcance de este corte

- Implementación masiva de catálogo, pedidos, inventario, portal B2B, facturación o
  integraciones externas.
- Reescritura de la solución, cambio de stack o microservicios.
- Reescritura del historial Git.

## Definition of Done de la fase

- [x] Configuración de desarrollo sin secretos y plantillas.
- [x] Onboarding transaccional con rol propietario y auditoría segura.
- [x] Entorno local reproducible (AppHost + PostgreSQL aislado).
- [x] Dockerfile y CI reproducible del backend.
- [ ] Login/logout y sesión real.
- [ ] Tenant resuelto en servidor y repositorios con ámbito.
- [ ] Pruebas de integración con PostgreSQL y aislamiento A/B.
- [ ] Documentación de API/auth y matriz de permisos.

## Actualización de cierre

Este backlog conserva los estados de la revisión inicial. Para el corte posterior de implementación
de autenticación, RBAC, administración, pruebas y UI, ver [revisión de cierre de fase 1](03-revision-cierre.md).
La fase se considera cerrada cuando CI y las verificaciones de plataforma/SMTP sean confirmadas,
no solo por el mensaje de commit.
