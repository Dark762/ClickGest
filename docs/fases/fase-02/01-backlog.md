# Fase 02 — Backlog priorizado

Todos los ítems nuevos están pendientes. Implementar por verticales pequeños (migración, aplicación, Dapper, API, UI compartida, pruebas y documentación) sobre develop mediante PR y CI verde.

## 2.1 — Datos maestros
| ID | Prioridad | Entrega |
| --- | --- | --- |
| 2.1-A1 | P0 | Preflight de datos históricos, diseño de migración incremental y pruebas de compatibilidad; códigos de permiso activos de catálogo |
| 2.1-A2 | P0 | Categorías y productos: búsqueda, paginación, alta/edición, archivo/reactivación, SKU normalizado, unidad base, precio e impuesto configurado; no editar existencias aquí |
| 2.1-A3 | P0 | Validación de cupo de productos concurrente con altas/cambios de plan, auditoría y regresión multi-tenant |
| 2.1-A4 | P0 | UI compartida, acceso desde inicio según permisos, formulario breve, estados vacíos, errores y uso de plan; diseño claro/oscuro/sistema y móvil |
| 2.1-A5 | P0 | Spike offline y primer acceso local de datos autorizados dentro de la arquitectura aprobada; pruebas de desconexión y aislamiento antes de considerar 2.1 cerrada |
| 2.1-B | P0 | Unidades/presentaciones y conversiones positivas, códigos de barras opcionales, configuración impositiva y precio básico; sin reglas avanzadas |
| 2.1-C | P0 | Clientes comerciales y proveedores: datos mínimos, contactos, documento fiscal opcional según caso; datos completos al emitir albarán valorado |
| 2.1-D | P0 | Importación de datos maestros, plantilla, previsualización, errores por fila y confirmación explícita atómica; deduplicación, cuota, auditoría y protección de fórmulas en exportación |
| 2.1-E | P1 | Exportación de catálogo y mejoras operativas justificadas por prueba real |

Orden inicial: A1–A4 en un primer corte ejecutable; A5 en paralelo conceptual desde A1, sin declarar soporte offline antes de probarlo. Unidades e impuestos mínimos son parte de A2; B amplía presentaciones. Permisos activos y datos existentes revisados antes de introducir nuevas columnas.

## Bloques siguientes (dependencias)
- 2.2 (P0): almacén inicial, recepción idempotente por lote, expiración, ledger de movimientos, ajustes auditados, reservas y FEFO. Resolver reconciliación de stock heredado antes de habilitar movimientos.
- 2.3 (P0): pedido/precio autorizado por servidor, reserva/consumo, preparación y entrega parcial, devolución y cancelación consistentes.
- 2.4 (P0): numeración concurrente, snapshot inmutable de emisor/receptor/líneas/impuestos, PDF comercial no fiscal, cobro básico y saldo; no reutilizar tabla de ventas heredada como emisor fiscal.
- 2.5 (P0): exportación conciliable en CSV/XLSX, dashboard, pruebas end-to-end y piloto con mayorista/asesoría. 
- Transversal P0: pruebas por tenant y rol, sincronización apropiada, migraciones no destructivas y regresión SaaS.

Referencias: [alcance](00-alcance-y-objetivos.md), [aceptación](05-criterios-de-aceptacion.md).
