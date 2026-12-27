# Fase 1 — Bloque 1: integridad y seguridad

Fecha: 2026-12-24. Base: develop, a9e21ea. Alcance exclusivo: correcciones de integridad, auditoría y esquema comercial heredado; no se inicia el catálogo ni se cambia el stack.

| Requisito | Entrega | Verificación |
| --- | --- | --- |
| Coherencia UUID | TenantRepository y UserRepository persisten el Id de dominio, como CustomerRepository y RoleRepository | Prueba HTTP de registro y auditoría compara IDs de las filas reales con los de JSON |
| Auditoría segura | Retirada de eventos heredados no utilizados, handler y publicación genérica; proyecciones de onboarding conservadas; JsonIgnore de PasswordHash, rechazo Guid.Empty | Prueba HTTP verifica cinco registros, actor, entidad y ausencia de credenciales/hash |
| Aislamiento comercial | Migración 0007, seis FK compuestas, tenant_id de sale_items obligatorio y backfill desde la venta | Test PostgreSQL de cruces A/B, escrituras propias, eliminación nullable y reaplicación |
| Secretos históricos | No se han leído valores ni modificado historial | Rotación y despliegue real requieren confirmación del propietario |

## Decisiones

- Auditoría explícita con proyecciones por operación y una transacción. No reintroducir la serialización de entidades, ni el envío de eventos antes del commit.
- Los UUID de pertenencia se validan en SQL y en aplicación; las identidades de actor siguen globales para conservar trazabilidad tras retirar una membresía. Los futuros casos de uso deben resolver tenant en servidor y filtrar todas las consultas.
- La migración 0007 se aplica después de 0006; no ejecuta DROP ni TRUNCATE ni borra datos. Se detiene si encuentra cruces antiguos. Ver [guía de migraciones PostgreSQL](../../base-de-datos/migraciones.md). Requiere ventana y backup antes de aplicar sobre datos existentes.
- La nueva columna tenant_id es obligatoria para futuras escrituras de sale_items. Por ahora no hay endpoints de esas tablas.

## Validación

El SDK .NET no está instalado en el entorno de edición; no se ejecutó build/test localmente. La [CI del commit de código `fbd89f4`](https://github.com/Dark762/ClickGest/actions/runs/51612684016) terminó en **success**: API, Blazor, AppHost y Watchdog, publicación y exclusión de privados, pruebas unitarias, integración PostgreSQL, HTTP y escaneo de secretos. El commit posterior que recoge esta evidencia únicamente modifica documentación; revisar los checks del HEAD de la PR antes de aprobar el merge. La prueba sobre copia histórica y rotación real se mantienen pendientes.

## Siguiente bloque

Cerrar los pendientes operativos y adoptar versionado formal de migraciones sin modificar bases existentes sin autorización. Mantener el resto de la fase 1 según el checklist del prompt maestro.
