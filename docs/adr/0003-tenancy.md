# ADR 0003 — Multi-tenancy y aislamiento de datos

- **Estado:** Aceptado para dirección; implementación pendiente.
- **Fecha:** 2026-12-13.
- **Contexto:** `Customer` es el titular contractual del SaaS; `Tenant` es la empresa
  operadora; `User` es una identidad global; `TenantUser` es la membresía con rol. La
  base es PostgreSQL compartida y los repositorios Dapper actuales no aplican ámbito de
  tenant.

## Problema

Evitar que un usuario de una empresa lea, modifique, borre, exporte o referencie datos de
otra, incluso manipulando IDs, rutas, cabeceras o filtros.

## Alternativas

1. **Base compartida con `tenant_id` obligatorio y resolución en servidor** (elegida).
2. Un esquema PostgreSQL por tenant.
3. Una base de datos por tenant.
4. Filtrar solo en la UI o confiar en el `TenantId` enviado por el cliente (rechazada).

## Decisión

- Una única base de datos en el MVP; todo dato de negocio propiedad de una empresa lleva
  `tenant_id` no nulo.
- El tenant activo se resuelve **en el servidor** desde la identidad autenticada y una
  membresía vigente en `TenantUser`; nunca se acepta como única fuente el body, la ruta o
  una cabecera.
- Los repositorios de negocio reciben un contexto de tenant obligatorio y filtran todas
  las consultas, escrituras, conteos, joins, reportes, exportaciones y jobs.
- Se añaden restricciones de integridad compuestas (por ejemplo, claves foráneas que
  incluyan `tenant_id`) para impedir referencias cruzadas.
- RLS se evaluará como defensa adicional, no como único control. Las conexiones no
  reutilizarán contexto de tenant entre peticiones.
- Operaciones globales de administración del SaaS usan permisos, rutas y casos de uso
  explícitos, con auditoría.
- El rol asignado en `TenantUser` debe pertenecer al mismo tenant.

## Consecuencias

- `IGenericRepository` global no es aceptable para datos de negocio; habrá contratos con
  ámbito de tenant.
- Aumenta el SQL explícito y la necesidad de tests A/B.
- Los jobs y exportaciones también deben resolver tenant y auditarse.
- Una fuga de contexto en una conexión compartida es un riesgo crítico: se probará
  concurrencia y reutilización.

## Pruebas y migración

- Tests A/B por endpoint y repositorio: leer, listar, modificar, borrar y referenciar IDs
  del otro tenant deben fallar.
- Tests de integridad: rol de otro tenant, membresía revocada y relaciones padre/hijo.
- La migración será incremental: añadir `tenant_id` donde falte, backfill controlado,
  restricciones y validación antes de bloquear escrituras.
