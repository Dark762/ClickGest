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
