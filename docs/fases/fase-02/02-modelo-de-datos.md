# Fase 02 — Modelo de datos incremental

Propuesta de evolución, no DDL ejecutado. Revisar [scripts vigentes](../../../ClickGest.Infrastructure/Scripts/Postgres) y [guía de migraciones](../../base-de-datos/migraciones.md) antes de cada cambio.

## Esquema de partida
| Tabla Management | Situación observada |
| --- | --- |
| categories | UUID, tenant_id, nombre, activo |
| products | UUID, tenant_id, categoría/proveedor opcionales, nombre, SKU opcional, base_price decimal(18,2), tax_percentage numeric(12,2), current_stock entero, activo, creación |
| suppliers / business_clients | UUID, tenant_id, nombre, tax_id opcional, activo |
| sales / sale_items | Modelo legado con invoice_number, totales y cantidades enteras; no es una solución fiscal validada |
| inventory_logs | Cantidad y balances enteros; sin lotes/FEFO/reservas |

0007 incorpora referencias comerciales compuestas por tenant, incluido sale_items. Conservar UUID e integridad histórica; no duplicar tablas equivalentes ni ejecutar DB.SQL sobre una base existente. No reutilizar sales como módulo de emisión fiscal.

## Primer corte: productos y categorías
- Identidad UUID estable, tenant_id obligatorio, unicidad de SKU normalizado por tenant (no global). Preflight: identificar colisiones y referencias inválidas; no inventar SKU ni fusionar productos. El SKU es opcional en altas, edición y reactivación; se normaliza al guardar (espacios exteriores eliminados, vacío como NULL), con unicidad solo cuando se informa. La búsqueda por nombre sigue disponible y el UUID identifica cada producto.
- Nombre, categoría opcional, unidad base, precio comercial e impuesto aplicable; no exponer current_stock como campo editable. No reinterpretar silenciosamente base_price ni tax_percentage: comprobar semántica y datos presentes antes de backfill. Archivado lógico, conservar referencias.
- Unidades esenciales y equivalencias positivas; presentación/código de barras opcionales con unicidad por empresa para códigos no vacíos. Catálogos de unidades y reglas de impuesto controlados, sin tasas rígidas en UI ni afirmaciones de conformidad fiscal.
- Propuesta de precisión a confirmar al implementar: cantidades/conversión numeric(18,6), precio unitario numeric(18,4), importes monetarios numeric(18,2); decimal en C#, redondeo explícito y uniforme. Migración sin pérdida de precisión. El coste no se expone a quien solo consulta catálogo.
- Agregar índices de filtrado por tenant y estado según consultas verificadas. Toda nueva referencia entre entidades comerciales exige FK compuesta (id, tenant_id) cuando corresponda.

## Capacidad y concurrencia
La capacidad de productos es por empresa y proviene del plan efectivo, no de valores hardcodeados. El conteo actual de suscripción incluye todos los productos, también archivados; mantener dicha semántica en alta e importación, y mostrarla de manera comprensible. No liberar cupo mediante borrado de historia. Respetar cero como ilimitado en planes válidos; revisar valores negativos/nulos y fallar cerrado ante plan inexistente o inválido. Usar transacción y mismo bloqueo de cliente que el flujo de cambio de plan (cliente antes de tenant cuando ambos se requieran); recomprobar plan, pertenencia y cupo antes de insertar, incluyendo importaciones. Pruebas concurrentes contra alta, importación y downgrade.

## Evolución posterior
- Cliente comercial y proveedor separados del cliente SaaS: contactos, dirección, identificación tipada y normalización sin excluir documentos válidos; mínimos por operación.
- Almacén inicial, lotes por producto, fecha de caducidad cuando aplica, movimientos idempotentes y reserva. Libro de movimientos como fuente de stock; resolver conciliación de current_stock antes de pasar a la nueva fuente, no mantener dos verdades editables.
- Pedido y líneas, preparación, entregas parciales, devoluciones; referencias y snapshots.
- Albarán comercial no fiscal, serie/año/tenant, fecha, referencia, instantáneas de identificación, líneas, bases, IVA/recargo según configuración, importes; cobros y saldos separados. No modificar snapshots confirmados; correcciones auditadas.
- Exportación de cabeceras/cobros y líneas conciliables, sin almacenar ficheros como fuente primaria de transacciones.

## Migración
Usar numeración siguiente libre tras comprobar journal (0001–0015 en referencia). No editar migraciones aplicadas. Preflight sobre copia y backup/restore; migraciones compatibles y reproducibles sobre base vacía y existente, pruebas de duplicados y referencias cruzadas. Registrar cualquier decisión de regularización. No se ha inspeccionado la base local real en esta revisión.

## Migración 0016 — primer corte
Añade unit_code nullable (legado sin unidad conocida), catalog_version bigint, índices únicos normalizados de SKU no vacío y categoría por tenant. Si existen colisiones históricas, el preflight aborta la transacción y conserva las filas. Consultas de diagnóstico (ejecutar sobre copia, no eliminar automáticamente):
```sql
SELECT tenant_id, lower(btrim(sku)) AS normalized_sku, count(*)
FROM Management.products WHERE nullif(btrim(sku),'') IS NOT NULL
GROUP BY tenant_id, lower(btrim(sku)) HAVING count(*)>1;
SELECT tenant_id, lower(btrim(name)) AS normalized_name, count(*)
FROM Management.categories GROUP BY tenant_id, lower(btrim(name)) HAVING count(*)>1;
```
Unidad obligatoria para nuevas altas y edición; SKU opcional (columna nullable e índice parcial existentes, sin nueva migración). La unidad faltante en registros legados se muestra como pendiente. No cambia precisión ni valores de base_price; nuevas altas definen precio neto comercial, en EUR, con hasta dos decimales, no fiscal. Validar semántica de precios existentes antes de venta. La migración 0016 mantenía tax_percentage entero; a partir de 0017 las altas y ediciones requieren porcentaje decimal entre 0 y 100, hasta dos decimales. No introduce perfiles fiscales. No modifica current_stock. No se aplica DDL a la base del propietario desde GitHub.

## Migración 0017 — impuesto decimal

Convierte tax_percentage de INT a numeric(12,2) sin pérdida de valores enteros históricos ni NULL. Se conserva el valor predeterminado existente. La precisión de 12 dígitos evita desbordar incluso valores legados fuera del rango comercial; el contrato de catálogo acepta exclusivamente 0–100 % con hasta dos decimales y rechaza precisión adicional sin redondeo silencioso. No modifica precios, existencias ni campos de facturación fiscal.

## Migración 0018 — presentaciones
Tabla product_presentations vinculada por FK compuesta (product_id,tenant_id); nombre único normalizado por producto, código de barras no vacío único por tenant, factor positivo numeric(18,6), precio neto numeric(18,2), versión y activo. Máximo operativo 100 formatos por producto. El producto archivado no habilita venta de sus formatos; la unidad base queda protegida si tiene presentaciones. Sin stock separado, sin modificación de filas existentes.

## Recepciones documentales (0030)

La tabla `Management.inventory_receipts` agrupa cabecera y líneas JSONB acotadas (máximo 100), con proveedor y nombre histórico, referencia, estado DRAFT/CONFIRMED, versión, autor, fecha de modificación y confirmación. Las líneas guardan producto, presentación, factor, cantidad, unidad base, lote, caducidad e identificador de lote confirmado. Borradores privados por empresa y autor; confirmados visibles a perfiles autorizados de la empresa e inmutables. La confirmación enlaza los movimientos de cada línea por `reference_id` igual al identificador de recepción. Se conserva el contrato anterior de recepción individual; sus movimientos históricos permanecen en Movimientos, sin agrupación retrospectiva. Las referencias repetidas del mismo proveedor solo se admiten explícitamente como entregas parciales; el bloqueo de tenant evita carreras.
