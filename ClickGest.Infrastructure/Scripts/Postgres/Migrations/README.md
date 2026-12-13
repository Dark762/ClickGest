# Base de datos PostgreSQL

## `DB.SQL`

`DB.SQL` es un **bootstrap destructivo** para bases de datos desechables de desarrollo:
incluye `DROP TABLE`/`DROP TYPE`. No debe ejecutarse contra datos existentes ni
producción.

## `Migrations/`

Las migraciones incrementales son idempotentes y no destructivas. Se aplican en orden
con `psql` o con la herramienta que adopte el equipo:

```powershell
psql "$env:CLICKGEST_CONNECTION" -f ClickGest.Infrastructure/Scripts/Postgres/Migrations/0001_roles_tenant_name_unique.sql
```

Migraciones disponibles:

| Versión | Cambio | Reversible |
| --- | --- | --- |
| 0001 | Índice único `Security.roles (tenant_id, name)` | `DROP INDEX IF EXISTS Security.ux_roles_tenant_name;` |

Pendiente: incorporar una herramienta formal de migraciones (por ejemplo, DbUp o
Flyway) y una tabla de versiones antes de la Fase 2.

### Migraciones siguientes

- 0002: tabla de sesiones y hash de refresh token.
- 0003: acción de auditoría LOGOUT.
- 0004: clave foránea compuesta entre rol y tenant.
- 0005: unicidad de email normalizado, permisos iniciales y concesión a Owner, operador y auditoría SaaS, integridad de invitaciones.
- 0006: verificación de correo y códigos de recuperación de un solo uso.

Aplicar en orden y con backup previo. 0005 se detiene ante colisiones de email (no elimina filas);
resolverlas de forma explícita y reintentar. Migraciones nuevas son idempotentes en el esquema esperado.
Evitar revertir 0005/0006 si contienen datos: exportar y planificar recuperación.
