# Fase 02 — Permisos operativos

Catálogo, clientes y proveedores están implementados en 2.1; los permisos de módulos restantes son propuestas. Mantener sin cambios los límites del contexto de plataforma SaaS, suscripción, membresías y perfiles protegidos. Usar PermissionCodes y políticas vigentes, ampliadas por módulo activo; validar en API, no únicamente en navegación.

| Área | Consulta propuesta | Gestión propuesta | Alcance |
| --- | --- | --- | --- |
| Catálogo | catalog.read | catalog.manage | Categorías, productos, unidades y precios comerciales mínimos |
| Clientes comerciales | clients.read | clients.manage | Solo empresa activa |
| Proveedores | suppliers.read | suppliers.manage | Solo empresa activa |
| Inventario/recepción | inventory.read | inventory.manage | Movimientos y lotes auditados |
| Pedidos/entregas | orders.read | orders.manage | Operación comercial, permisos más finos si el flujo lo requiere |
| Albaranes | delivery_notes.read | delivery_notes.manage | Documento comercial no fiscal |
| Cobros | collections.read | collections.manage | Acciones y datos económicos restringidos |
| Exportación | reports.read | reports.export | Exportaciones dentro de los permisos de origen |

No sembrar permisos de módulos inexistentes. Para 2.1-A, migrar únicamente catálogo y la relación de permisos a perfiles estándar autorizados Propietario y Administrador, también en empresas existentes y nuevas. Revisar autorización explícita de costes: no devolverlos en DTO de consulta general; restringirlos a permiso específico si se incorporan. No ampliar privilegios automáticamente a Empleado, Lector, roles personalizados. Los perfiles de negocio (ventas, almacén, reparto) serán asignables solo cuando dispongan de módulos reales. Permitir delegar permisos operativos activos expresamente autorizados, sin convertir un rol personalizado en propietario, administrador SaaS o gestor de suscripción. Conservar transferencia de propiedad independiente.

Toda consulta, modificación, importación y exportación: contexto tenant derivado de sesión/membresía válida, suscripción habilitada, autorización de acción, filtro tenant y relaciones compuestas. No aceptar tenant arbitrario de la petición. Probar acceso directo por identificador ajeno, rol sin permiso, sesión revocada, plan no habilitado, operador SaaS sin contexto comercial, y éxito con rol habilitado. Los borradores offline no conceden privilegios y se reautorizan al sincronizar.


## Perfiles múltiples y ciclo de vida de roles (migración 0022)

- Una membresía por usuario y empresa conserva un rol principal obligatorio para gestionar propiedad y perfiles protegidos. Puede recibir hasta 20 roles personalizados adicionales activos, distintos entre sí y del principal. El acceso efectivo es la unión de permisos delegables vigentes; no hay duplicación de plazas de suscripción.
- Propietario y Administrador estándar son perfiles exclusivos (sin roles adicionales). No se pueden archivar ni convertir en personalizados. La transferencia de propiedad sigue siendo un proceso separado y limpia los roles adicionales de ambas membresías.
- Desde 0023 solo existen perfiles estándar Propietario, Administrador, Empleado y Consulta, y roles personalizados por empresa. Se retira el perfil transitorio de 0014 antes de publicar: las membresías e invitaciones pendientes vigentes afectadas pasan a Consulta sin elevar privilegios. Consulta conserva `roles.read`, pero no `users.read`; el propietario puede delegar ese permiso de forma explícita en un rol personalizado. Las sesiones afectadas se revocan. Si existe un perfil inactivo con asignaciones vivas o una configuración no equivalente, el migrador aborta sin modificar datos. Las referencias históricas de invitaciones se conservan en auditoría y no se falsifica su rol original. Los perfiles personalizados ya renombrados se conservan.
- Roles personalizados: crear, editar, duplicar, archivar y reactivar; eliminar definitivamente solo cuando se demuestra que nunca se utilizaron (0024). Archivo bloqueado por cualquier membresía principal/adicional o invitación pendiente vigente. Reasignar desde Usuarios y cancelar invitaciones pendientes antes de archivar; la invitación inicial conserva un único rol principal, y los adicionales se configuran tras la aceptación. No hay reasignación masiva automática.
- API: PUT /api/tenant/admin/members/{userId}/roles (PrimaryRoleId, AdditionalRoleIds), PUT /api/tenant/admin/roles/{id}/state (IsActive). El endpoint singular mantiene compatibilidad y sustituye los roles por uno solo. Cambios de asignación/permisos revocan las sesiones afectadas y se auditan; la API recalcula permisos efectivos en cada petición, login, refresh y /me. Las escrituras de catálogo y partes vuelven a verificar permisos bajo bloqueo. Sincronizar cambios únicamente con conexión y sesión válida.
- Validación: pruebas de regresión para unión, archivo bloqueado, reactivación, revocación, perfiles protegidos y límite de una membresía. Verificar CI y prueba visual local antes de cerrar.

## Ciclo de vida y eliminación segura (0024)
- Editor y confirmación de acciones en diálogos independientes, con nombre de copia único sugerido y solo permisos delegables. Se puede editar o duplicar un perfil personalizado archivado sin reactivarlo. La copia nace con una identidad nueva y no copia usuarios ni invitaciones.
- Archivo bloqueado por membresías principales/adicionales o invitaciones pendientes vigentes; las tarjetas presentan cantidades y motivo del bloqueo. Eliminación definitiva exige cero asociaciones actuales y ninguna evidencia de uso histórico, incluidas invitaciones canceladas/caducadas. Un rol con uso histórico puede archivarse una vez liberado. No se eliminan perfiles estándar.
- `Security.roles.has_usage_history` marca permanentemente el uso mediante triggers de membresías principales, adicionales e invitaciones. Backfill conservador de roles con asociaciones o auditoría de asignación, así como de roles anteriores a 0022 o sin evidencia suficiente de creación posterior, dado que no puede probarse su no utilización. El backend revalida bajo bloqueo del tenant y registra eliminación en auditoría. `DELETE /api/tenant/admin/roles/{id}` responde 204 si elimina, 409 si está o estuvo en uso o su historial no es verificable, 404 si no existe/no es personalizado, 403 sin autorización.
- La capacidad de borrado y los recuentos se muestran solo a perfiles autorizados; no se amplían privilegios ni se alteran plazas de suscripción. Los cambios de permisos siguen revocando sesiones. La edición y confirmación requieren conexión vigente; los errores no se ocultan detrás del diálogo.

## Presentación de roles personalizados

- Cuadrícula compacta independiente de los perfiles estándar: una a cuatro columnas según el ancho real disponible, sin estirar un único rol en pantallas amplias. Vista alternativa de tabla, con estado, permisos efectivos y recuentos solo si se dispone de autorización para consultar usuarios.
- Buscador por nombre/descripción, filtro de estado (todos/activos/archivados), filtro por asignación (solo con permiso de consulta de usuarios), orden por nombre, fecha de alta real (`created_at` existente en base de datos) o usuarios asignados si están autorizados. Paginación de 12 roles sobre el catálogo de la empresa activa, sin nuevas consultas por tarjeta; reinicio de página al cambiar filtros y ajuste al recargar.
- Ver permisos abre un diálogo de consulta; editar conserva el diálogo existente. Duplicar, archivar/reactivar y eliminar se agrupan en el menú contextual, con acciones bloqueadas y motivo cuando corresponda. Sin cambios en las reglas del servidor, aislamiento tenant, revocación, roles estándar, invitaciones ni eliminación segura de 0024.
- Estilos compartidos Web/MAUI, temas claro/oscuro/sistema, foco visible y movimiento reducido. Comprobar localmente con 1, 13 y más roles, filtros sin resultados, última página tras eliminar/archivar, vista tabla y tarjeta, roles sin permiso de consulta de usuarios y conexión perdida (acciones de escritura bloqueadas tras fallo de carga).
