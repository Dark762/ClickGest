
### Migraciones siguientes

- 0002: tabla de sesiones y hash de refresh token.
- 0003: acción de auditoría LOGOUT.
- 0004: clave foránea compuesta entre rol y tenant.
- 0005: unicidad de email normalizado, permisos iniciales y concesión a Owner, operador y auditoría SaaS, integridad de invitaciones.
- 0006: verificación de correo y códigos de recuperación de un solo uso.

Aplicar en orden y con backup previo. 0005 se detiene ante colisiones de email (no elimina filas);
resolverlas de forma explícita y reintentar. Migraciones nuevas son idempotentes en el esquema esperado.
Evitar revertir 0005/0006 si contienen datos: exportar y planificar recuperación.
