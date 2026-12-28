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
- Roles personalizados: crear, editar, duplicar, archivar (sin borrado físico) y reactivar. Archivo bloqueado por cualquier membresía principal/adicional o invitación pendiente vigente. Reasignar desde Usuarios y cancelar invitaciones pendientes antes de archivar; la invitación inicial conserva un único rol principal, y los adicionales se configuran tras la aceptación. No hay reasignación masiva automática.
- API: PUT /api/tenant/admin/members/{userId}/roles (PrimaryRoleId, AdditionalRoleIds), PUT /api/tenant/admin/roles/{id}/state (IsActive). El endpoint singular mantiene compatibilidad y sustituye los roles por uno solo. Cambios de asignación/permisos revocan las sesiones afectadas y se auditan; la API recalcula permisos efectivos en cada petición, login, refresh y /me. Las escrituras de catálogo y partes vuelven a verificar permisos bajo bloqueo. Sincronizar cambios únicamente con conexión y sesión válida.
- Validación: pruebas de regresión para unión, archivo bloqueado, reactivación, revocación, perfiles protegidos y límite de una membresía. Verificar CI y prueba visual local antes de cerrar.
