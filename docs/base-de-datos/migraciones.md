# Base de datos PostgreSQL

Los scripts se mantienen en [ClickGest.Infrastructure/Scripts/Postgres](../../ClickGest.Infrastructure/Scripts/Postgres); esta guía centraliza sus instrucciones. Ejecutar los comandos desde la raíz del repositorio.

## `DB.SQL`

`DB.SQL` es un **bootstrap destructivo** para bases de datos desechables de desarrollo:
incluye `DROP TABLE`/`DROP TYPE`. No debe ejecutarse contra datos existentes ni
producción.

## `Migrations/`

Los archivos incrementales están en [Migrations/](../../ClickGest.Infrastructure/Scripts/Postgres/Migrations). Para bases existentes, utilizar exclusivamente el ejecutor formal descrito al final de esta guía, después de comprobar el backup en una copia. No saltar el registro de versiones y checksums ejecutando manualmente archivos SQL.

Migraciones disponibles:

| Versión | Cambio | Reversible |
| --- | --- | --- |
| 0001 | Índice único `Security.roles (tenant_id, name)` | `DROP INDEX IF EXISTS Security.ux_roles_tenant_name;` |

El ejecutor formal ya está incorporado; ver [ADR 0004](../adr/0004-migraciones.md).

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

El perfil Administrador de 0010 evoluciona con 0014; la descripción anterior documenta el estado de aquella migración.

### 0011 — Sesiones independientes de plataforma

Aplicar después de 0010 antes de desplegar la API. Permite sesiones sin tenant exclusivamente para operadores provisionados en Security.platform_admins, añade auditoría de sesión SaaS sin cliente asociado y preferencias de apariencia por operador y dispositivo. Conserva todas las sesiones y relaciones existentes. No concede permisos ni modifica suscripciones. Para revertir, primero revocar/eliminar controladamente las sesiones sin tenant y conservar la auditoría histórica; no ejecutar DB.SQL contra datos existentes.

### 0012 — Gestión de suscripciones

Aplicar después de 0011. Vincula cada cliente SaaS a su titular contractual por ID de usuario; para clientes anteriores solo se enlaza automáticamente si el correo de contacto coincide con un propietario real de una empresa del cliente. Revisar titulares no vinculados antes de habilitar el acceso. Las solicitudes conservan el plan de origen, precio solicitado, fecha, resolución y operador. No efectúa pagos, no borra datos ni concede permisos SaaS a clientes. La aprobación comprueba precio, plan y capacidad (empresas, usuarios e invitaciones pendientes y productos por empresa). Las cuentas vencidas no suspendidas solo pueden acceder al área de suscripción, apariencia y sesión.

### 0013 — Historial de suscripciones

Añade historial con baseline explícito, altas y cambios reales; no representa cobros.

### 0014 — Transferencia de propiedad

Añade transferencias de propiedad auditadas y amplía el perfil Administrador estándar. Conservó los permisos anteriores de consulta en un perfil transitorio para no elevar privilegios automáticamente; este perfil se retira en 0023.

### 0015 — Identificación y revocación de sesiones

Añade identidad lógica de sesión y metadatos declarativos de dispositivo; las sesiones históricas pueden quedar sin identificar. La revocación de otras sesiones preserva la actual.

### 0016 — Catálogo inicial

Añade unidad base, versión de edición, índices únicos normalizados y permisos de catálogo; mantiene SKU opcional y valores históricos.

### 0017 — Porcentaje de impuesto decimal

Convierte `Management.products.tax_percentage` de `INT` a `numeric(12,2)` preservando valores enteros, NULL y el predeterminado. El backend valida 0–100 % y hasta dos decimales; no redondea una entrada de precisión superior. Aplicar con el ejecutor formal antes de arrancar la API actualizada, tras backup y prueba en una copia. El cambio puede adquirir un bloqueo de tabla; no revertir a INT si existen porcentajes fraccionarios. El bootstrap histórico conserva INT y el ejecutor aplica 0017 en instalaciones nuevas.

## Ejecución formal desde el corte de consolidación

`dotnet run --project ClickGest.API -- --cg-migrate` registra cada archivo y su checksum bajo bloqueo; reejecución segura. `--cg-init-db` solo para una base vacía. Probar primero sobre copia con backup. Ver [validación operativa de Fase 01](../fases/fase-00-01/04-validacion-operativa.md).


### 0022 — Roles adicionales por membresía

Añade `Security.tenant_user_additional_roles` y la vista `Security.effective_tenant_roles`. Conserva `Security.tenant_users.role_id` como perfil principal y no modifica las membresías existentes. Claves compuestas preservan aislamiento entre empresas; los roles adicionales son personalizados activos y no otorgan propiedad ni administración. Aplicar con `--cg-migrate` antes de iniciar la API actualizada, previa copia de seguridad. Ver [permisos operativos](../fases/fase-02/03-permisos-operativos.md).

### 0023 — Retirada del administrador transitorio

Migra solo el rol histórico `CG:LegacyAdministrator` a Consulta (`CG:Reader`) para membresías y las invitaciones pendientes vigentes; no añade permisos, reduce la consulta de equipo (`users.read`) y no crea roles nuevos. Revoca sesiones de las membresías afectadas y audita reasignaciones y retirada. Las invitaciones expiradas o históricas conservan estado e ID; su referencia al rol retirado se conserva en auditoría y queda nula en la fila. Si hay miembros o invitaciones vigentes con perfil inactivo, permisos adicionales en Consulta o relaciones adicionales anómalas, aborta la transacción y exige revisión explícita. Los roles personalizados convertidos y los demás perfiles no se alteran. Conserva los scripts 0014 y 0022 intactos. Ejecutar `--cg-migrate` con API detenida y backup previo; comprobar después las asignaciones en Usuarios y roles.

### 0024 — Historial permanente de uso de roles personalizados

Añade `Security.roles.has_usage_history` y triggers para membresías principales, adicionales e invitaciones. El backfill protege roles con asociaciones vigentes o históricas, auditoría de asignaciones y aquellos cuyo historial anterior a 0022 no permite probar que nunca se usaron. El rol usado conserva la marca aun tras reasignar usuarios o cancelar invitaciones. Permite borrado definitivo exclusivamente de roles personalizados sin uso verificable, con auditoría y bloqueo del tenant. No altera permisos ni membresías existentes. Ejecutar mediante `--cg-migrate` antes de iniciar la API actualizada.

### 0025 — inventario y flujo comercial no fiscal

Migración incremental: crea almacenes, configuración de lote/caducidad, saldos y movimientos, reservas/pedidos, documentos y lotes de entrega, serie por tenant/año, cobros y recibos de idempotencia. Preserva las tablas legadas de ventas; migra stock positivo como saldo de apertura sin lote conocido y deja current_stock como snapshot de solo lectura. Aborta ante saldo negativo o positivo sin unidad base; resolver en copia antes de reintentar, sin inventar lote o unidad. No ejecutar manualmente; backup y migrador formal. Añade permisos activos solamente a Propietario y Administrador estándar; reiniciar sesión para ver navegación y delegar explícitamente. No hay migración inversa destructiva: restaurar copia si es necesario.

### 0026 — Controles independientes de código de lote y caducidad

Retira únicamente el CHECK de 0025 que obligaba a activar el código de lote al exigir caducidad. Conserva todas las preferencias, saldos, movimientos, IDs de lote internos, claves compuestas y unicidad por tenant/producto/código/fecha. Una recepción sin código y con caducidad se agrupa por su fecha e identidad interna, y participa en FEFO. No crea códigos ficticios ni modifica históricos. Aplicar con `--cg-migrate` antes de iniciar la API actualizada, previa copia de seguridad; no alterar 0025.

### 0027 — Zona horaria predeterminada de PostgreSQL

Configura `Europe/Madrid` exclusivamente en la base ClickGest (no en todo el clúster), mediante `ALTER DATABASE` sobre el nombre de la base actual. Requiere que el usuario del migrador sea propietario de la base o tenga privilegios equivalentes. No altera tablas, instantes históricos ni fechas civiles. PostgreSQL aplica CET/CEST automáticamente. Una configuración explícita de usuario o cliente puede prevalecer sobre el valor predeterminado.

La API, Dapper y el migrador fuerzan `Timezone=UTC` en la cadena de conexión técnica, sin modificar los secretos, para preservar la semántica de instantes, vencimientos y operaciones del backend. Los calendarios comerciales y la interfaz continúan utilizando `Europe/Madrid` de forma explícita. Los campos `timestamptz` conservan el instante; los campos `date` se mantienen sin conversión.

Con backup previo y la API detenida, ejecutar:

```bash
dotnet run --project ClickGest.API -- --cg-migrate
```

Reiniciar la API y cerrar/reabrir la conexión de DBeaver, pgAdmin o psql (el ajuste solo afecta sesiones nuevas). Verificar desde una conexión administrativa sin zona explícita:

```sql
SHOW TimeZone;
SELECT now() AS hora_madrid, now() AT TIME ZONE 'UTC' AS hora_utc;
```

El primer resultado debe ser `Europe/Madrid`; el backend seguirá devolviendo `UTC` en `SHOW TimeZone`. Si se requiere revertir el valor predeterminado, restaurar la configuración anterior mediante una nueva migración; no editar 0027 ni su checksum. No requiere reiniciar PostgreSQL.

### 0033 — Devoluciones parciales y reembolsos

Sustituye índice único de documento compensatorio por índice de búsqueda, añade referencia de reembolso y restricción de signo en cobros, vista de saldos comerciales. No modifica filas históricas ni borra documentos. Aplicar con backup mediante migrador habitual, verificar saldos y exportación. No se utiliza emisión fiscal.
