# ADR 0005 — Consolidación incremental del dominio

- **Estado:** Aceptado.
- **Contexto:** La Fase 02 incorporó reglas comerciales en `OperationsStore`. Se mantiene el monolito modular, .NET 10, Blazor/MAUI, PostgreSQL, Dapper y el aislamiento multi-tenant.

## Contraste con la base local

Se comparó el DDL aportado por el propietario con los scripts de `develop` (DB.SQL y migraciones 0001–0032): coinciden los nombres de las 63 tablas de negocio y seguridad (management y security), sin tablas adicionales ni faltantes. Se observaron los triggers de inmutabilidad de documentos, líneas, lotes y cobros, movimientos, roles y suscripción. El dump no contiene `security.schema_migrations`, que crea el migrador al ejecutarse: no acredita versiones aplicadas ni equivalencia exhaustiva de columnas, índices, funciones o datos. No se importa el archivo al repositorio, no se modifica ni se ejecuta DDL, ni se reconstruye la base. No se debe ejecutar DB.SQL contra una base existente para reconciliar el historial.

## Decisión

- Domain: agrupar archivos de identidad, tenencia y auditoría; las entidades y los contratos anteriores conservan namespace y API para compatibilidad. Nuevos módulos Catalog, Parties, Inventory, Orders, CommercialDocuments y Collections contienen entidades/snapshots y reglas/objetos de valor sin dependencias de Application, Dapper o SQL.
- Las reservas usan el modelo de lote bajo el bloqueo existente. Reglas de precisión de unidades conservadas en Shared (también se compilan en UI); FEFO y filtros de elegibilidad permanecen en SQL, mientras la decisión de cantidad reservable es del dominio. No redondear saldos persistidos.
- Domain decide estados de pedido, cantidad entregable, requisitos de recepción, saldo y devoluciones, identificación y series comerciales, validación de catálogo/contactos y redondeo acumulado por entrega. No emite documentos fiscales.
- Application: conserva DTOs y contratos públicos, separa contratos de operaciones por área, adapta validaciones de catálogo/contacto al dominio y valida la forma de los comandos. Tipos y contratos HTTP/JSON no cambian.
- Infrastructure: separa OperationsStore en archivos parciales de inventario/recepciones, pedidos, documentos/cobros, alertas, branding e informes; conserva una sola implementación y unidad transaccional. SQL parametrizado, bloqueo cliente/tenant, permisos efectivos, auditoría/idempotencia, integridad compuesta, secuencias y triggers se mantienen. No se sustituye el store por operaciones independientes que puedan romper la atomicidad de entrega, venta o recepción.
- No se crean entidades espejo para tablas técnicas, informes o joins. Clientes/proveedores comparten reglas de contacto pero siguen diferenciados en tablas/contratos. Suscripciones incorpora el objeto PlanCapacity, reutilizado al comprobar cupo de productos, empresas y usuarios. No altera la política heredada: productos rechazan cupos negativos, mientras empresas/usuarios tratan límites no positivos como ilimitados. Revisar esta discrepancia mediante una auditoría de datos separada antes de endurecerla. El plan efectivo, conteos, SQL de downgrade, permisos y bloqueos siguen en sus stores. Acceso SaaS y administración conservan su modelo y comportamiento actual.

## Verificación y alcance

Pruebas unitarias de dominio sin PostgreSQL (reservas, caducidad, cantidades, estados, entrega parcial, importes, cobro, devolución, requisitos de identificación y comandos). Mantener todas las pruebas existentes de API/PostgreSQL y ejecución de CI. No hay migraciones ni dependencias nuevas. La UI, permisos, contratos, nombres de tablas y flujos offline permanecen iguales.

Refactor futuro: cuando exista motivo funcional, separar casos de uso transaccionales mediante puertos de persistencia específicos (no introducir un servicio que solo reenvíe llamadas), y evolucionar suscripciones/roles con pruebas propias. La reorganización no demuestra compatibilidad con otros motores ni cierre de Fase 02.
