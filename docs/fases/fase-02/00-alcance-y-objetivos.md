# Fase 02 — Alcance y objetivos

Estado: iniciada en planificación. Referencia: develop `2ad47ebcaba30f36412e95e37c8c43d2dc982aa8`. El 27/12/2026 el propietario confirmó que Fundamentos SaaS estaba completo y correcto hasta el momento en su entorno. Esta aceptación funcional habilita iniciar el MVP; no certifica individualmente los controles pendientes de [Fase 01](../fase-00-01/04-validacion-operativa.md) ni autoriza publicar en producción.

## Punto de partida verificado en código
- Se mantiene el stack modular, actualizado a .NET 11 según ADR 0007, Blazor, .NET MAUI Blazor Hybrid, PostgreSQL, Dapper, migraciones incrementales y autorización multi-tenant.
- Existen tablas básicas categories, products, suppliers, business_clients, sales, sale_items e inventory_logs, y restricciones de integridad por tenant de la migración 0007. No equivalen a módulos comerciales implementados: faltan casos de uso, API y UI operativa.
- Management.customers identifica al cliente de la suscripción SaaS; Management.business_clients pertenece a las operaciones B2B de cada empresa. No fusionarlos.
- Hay control de capacidad por plan en administración; falta aplicarlo a la creación/importación de productos. Autorización existente centrada en equipo y empresa, no en módulos comerciales.
- Web offline actual: fallback público y preferencias; todavía no ejecuta el ERP privado desconectado. Véase [estrategia](04-estrategia-offline.md).

## Entregas incrementales
| Bloque | Alcance | Resultado verificable |
| --- | --- | --- |
| 2.1 | Catálogo, categorías, unidades esenciales, precios básicos, clientes, proveedores e importación | Datos maestros utilizables desde UI y API, separados por empresa y sujetos a capacidad |
| 2.2 | Inventario y recepción de compras | Almacén inicial por empresa, lotes, caducidad, movimientos, reservas y selección FEFO |
| 2.3 | Pedidos, preparación y entrega | Reserva concurrente, entrega total/parcial y devolución auditada |
| 2.4 | Albaranes comerciales valorados y cobros | PDF no fiscal, series por tenant/año, snapshots y cobros parciales conciliables |
| 2.5 | Exportación y dashboard | CSV/XLSX de cabeceras y líneas, filtros, indicadores reales y piloto con mayorista/asesoría |

En todos los bloques: adaptación responsive, modo claro/oscuro/sistema, permisos explícitos, pruebas y recuperación offline aplicable. La arquitectura offline se aborda desde 2.1, no al final. No introducir dependencias externas obligatorias.

Fuera del MVP: portal B2B, múltiples almacenes completos, picking avanzado, peso variable, retornables, promociones avanzadas y autoventa/liquidación en ruta (Fase 3); OCR y facturación fiscal (Fase 4/5, con hitos independientes establecidos en el maestro). No emitir ni promocionar facturas fiscales.

## Documentos de trabajo
- [Backlog](01-backlog.md)
- [Modelo de datos](02-modelo-de-datos.md)
- [Permisos](03-permisos-operativos.md)
- [Offline](04-estrategia-offline.md)
- [Criterios de aceptación](05-criterios-de-aceptacion.md)
- [Especificación maestra](../../CLICKGEST_PROMPT_MAESTRO.md), fuente de verdad ante conflictos.
