# Fase 02 — Permisos operativos

Propuesta; ningún permiso nuevo está implementado aún. Mantener sin cambios los límites del contexto de plataforma SaaS, suscripción, membresías y perfiles protegidos. Usar PermissionCodes y políticas vigentes, ampliadas por módulo activo; validar en API, no únicamente en navegación.

| Área | Consulta propuesta | Gestión propuesta | Alcance |
| --- | --- | --- | --- |
| Catálogo | catalog.read | catalog.manage | Categorías, productos, unidades y precios comerciales mínimos |
| Clientes comerciales | business_clients.read | business_clients.manage | Solo empresa activa |
| Proveedores | suppliers.read | suppliers.manage | Solo empresa activa |
| Inventario/recepción | inventory.read | inventory.manage | Movimientos y lotes auditados |
| Pedidos/entregas | orders.read | orders.manage | Operación comercial, permisos más finos si el flujo lo requiere |
| Albaranes | delivery_notes.read | delivery_notes.manage | Documento comercial no fiscal |
| Cobros | collections.read | collections.manage | Acciones y datos económicos restringidos |
| Exportación | reports.read | reports.export | Exportaciones dentro de los permisos de origen |

No sembrar permisos de módulos inexistentes. Para 2.1-A, migrar únicamente catálogo y la relación de permisos a perfiles estándar autorizados Propietario y Administrador, también en empresas existentes y nuevas. Revisar autorización explícita de costes: no devolverlos en DTO de consulta general; restringirlos a permiso específico si se incorporan. No ampliar privilegios automáticamente a Empleado, Lector, roles legados ni personalizados. Los perfiles de negocio (ventas, almacén, reparto) serán asignables solo cuando dispongan de módulos reales. Permitir delegar permisos operativos activos expresamente autorizados, sin convertir un rol personalizado en propietario, administrador SaaS o gestor de suscripción. Conservar transferencia de propiedad independiente.

Toda consulta, modificación, importación y exportación: contexto tenant derivado de sesión/membresía válida, suscripción habilitada, autorización de acción, filtro tenant y relaciones compuestas. No aceptar tenant arbitrario de la petición. Probar acceso directo por identificador ajeno, rol sin permiso, sesión revocada, plan no habilitado, operador SaaS sin contexto comercial, y éxito con rol habilitado. Los borradores offline no conceden privilegios y se reautorizan al sincronizar.
