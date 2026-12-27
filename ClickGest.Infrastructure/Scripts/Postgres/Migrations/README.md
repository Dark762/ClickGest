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

### 0007 — Integridad multi-tenant comercial

Aplica después de 0006. Añade `sale_items.tenant_id` y lo completa desde la venta
asociada; valida luego seis relaciones compuestas: producto/categoría,
producto/proveedor, venta/cliente comercial, línea/venta, línea/producto y
movimiento/producto. Conserva los FK originales y las reglas de borrado.

Requiere PostgreSQL 16 o posterior y copia de seguridad previa. Probar primero en
una copia representativa, con una ventana de mantenimiento: la validación puede
adquirir bloqueos sobre las tablas. Si existen cruces históricos entre tenants,
la migración falla atómicamente; no modifica ni elimina referencias para
forzar que pasen. Corregir los datos con autorización, repetir y verificar.
El código futuro que inserte líneas deberá proporcionar explícitamente
`tenant_id`. No eliminar la columna ni revertir claves con datos en producción
sin plan de recuperación; restaurar el backup ante una incidencia de migración.

### 0008 — Preferencias de apariencia

Aplica después de 0007. Guarda modo claro, oscuro o sistema por usuario, empresa y plataforma (web, mobile, desktop). La FK compuesta elimina las preferencias al eliminar la membresía. No guarda credenciales ni datos de sesión.

### 0009 — Registro progresivo

Aplicar después de 0008. Añade solicitudes de registro (correo, hash temporal de contraseña, hash de código, expiración), sesiones limitadas de incorporación (hash, usuario, expiración) y tipos DNI, TIE, pasaporte y otro documento. No modifica cuentas existentes ni activa empresas. No ejecutar DB.SQL contra datos existentes. Eliminar registros caducados periódicamente como parte del mantenimiento. No exponer los hashes en logs, exportaciones o copias compartidas.

### 0010 — Roles estándar e invitaciones por correo

Aplicar después de 0009 antes de desplegar la API. Añade el origen de plantilla y provisiona Administrador (consulta del equipo), Consulta (catálogo de roles) y Empleado (sin privilegios administrativos) en todos los tenants actuales y nuevos. Conserva roles personalizados, propietarios, asignaciones y permisos históricos. El prefijo interno `CG:` queda reservado; si excepcionalmente existe una colisión histórica de nombre, la migración falla atómicamente: revisar el rol en una copia antes de renombrarlo, nunca promoverlo automáticamente. Los perfiles de módulos no implementados quedan pendientes. Las nuevas invitaciones entregan el token únicamente por SMTP; las anteriores no se consideran prueba de correo verificado. Configurar Mail:PublicWebUrl (HTTPS), Mail:Host y remitente. El backend limita la delegación a permisos implementados y reserva la administración sensible al propietario.

### 0011 — Sesiones independientes de plataforma

Aplicar después de 0010 antes de desplegar la API. Permite sesiones sin tenant exclusivamente para operadores provisionados en Security.platform_admins, añade auditoría de sesión SaaS sin cliente asociado y preferencias de apariencia por operador y dispositivo. Conserva todas las sesiones y relaciones existentes. No concede permisos ni modifica suscripciones. Para revertir, primero revocar/eliminar controladamente las sesiones sin tenant y conservar la auditoría histórica; no ejecutar DB.SQL contra datos existentes.

### 0012 — Gestión de suscripciones

Aplicar después de 0011. Vincula cada cliente SaaS a su titular contractual por ID de usuario; para clientes anteriores solo se enlaza automáticamente si el correo de contacto coincide con un propietario real de una empresa del cliente. Revisar titulares no vinculados antes de habilitar el acceso. Las solicitudes conservan el plan de origen, precio solicitado, fecha, resolución y operador. No efectúa pagos, no borra datos ni concede permisos SaaS a clientes. La aprobación comprueba precio, plan y capacidad (empresas, usuarios e invitaciones pendientes y productos por empresa). Las cuentas vencidas no suspendidas solo pueden acceder al área de suscripción, apariencia y sesión.

## Ejecución formal desde el corte de consolidación

`dotnet run --project ClickGest.API -- --cg-migrate` registra cada archivo y su checksum bajo bloqueo; reejecución segura. `--cg-init-db` solo para una base vacía. Probar primero sobre copia con backup. 0013 añade historial de suscripciones con baseline explícito, altas y cambios reales; no representa cobros.
