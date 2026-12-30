# Fase 02 — Backlog priorizado

Todos los ítems nuevos están pendientes. Implementar por verticales pequeños (migración, aplicación, Dapper, API, UI compartida, pruebas y documentación) sobre develop mediante PR y CI verde.

## 2.1 — Datos maestros
| ID | Prioridad | Entrega |
| --- | --- | --- |
| 2.1-A1 | P0 | Preflight de datos históricos, diseño de migración incremental y pruebas de compatibilidad; códigos de permiso activos de catálogo |
| 2.1-A2 | P0 | Categorías y productos: búsqueda, paginación, alta/edición, archivo/reactivación, SKU opcional y normalizado si se informa, unidad base, precio e impuesto configurado; no editar existencias aquí |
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

## Entrega 2.1-A — catálogo inicial
Implementación inicial en este PR: migración 0016, CRUD sin borrado físico, búsqueda, filtros/paginación de productos, categorías, unidad base, precio comercial (EUR, dos decimales) y porcentaje de impuesto configurable (decimal con hasta dos posiciones desde 0017), permisos de consulta/gestión, cuota por empresa y versión de edición. El precio histórico permanece sin conversión; revisar su significado antes de usarlo en ventas. La migración no rellena SKU, unidad ni impuestos faltantes en registros legados; exigir regularización de unidad e impuesto al editar/reactivar; el SKU es opcional, la ausencia se representa como NULL. Se conserva el stock legado sin edición. Los productos archivados cuentan para la cuota. Conflictos devueltos explícitamente, auditoría de acción/entidad e identidad.

La escritura comparte el bloqueo del cliente con cambios de plan y toma después el del tenant; se revalida pertenencia, permiso y plan al iniciar la escritura. Se homologa el orden de bloqueo de emisión/aceptación de invitaciones y edición de empresa para evitar inversiones con el nuevo catálogo; no cambia el modelo SaaS. El acceso a API requiere ambos permisos para gestionar. El corte no incluye presentaciones/conversiones, clientes/proveedores, importación ni motor offline privado; siguen pendientes. No marcar aceptación hasta verificar CI y entorno del propietario.

## Entrega 2.1-B — presentaciones
Formatos de venta por producto, conversión positiva decimal a su unidad base, precio neto por presentación, código de barras opcional único por empresa, archivado lógico, versión y auditoría. El producto conserva su stock único y cupo. Se impide cambiar la unidad base si ya existen presentaciones. No se declaran operaciones de inventario ni fiscalidad implementadas. Validación operativa pendiente.

## Entrega 2.1-C — directorios comerciales
Clientes comerciales y proveedores son fichas independientes de los clientes SaaS. Datos opcionales de contacto, dirección y documento; permisos de lectura/gestión independientes por área, edición versionada y archivado lógico. No se afirma validación fiscal del documento; completar los datos necesarios al emitir albarán valorado. La prueba de interfaz y los bloques D/E y A5 siguen pendientes.

## Entrega 2.1-D/E — primer corte CSV de productos
Plantilla delimitada por punto y coma, 500 altas máximo por operación, preview con errores de fila, revalidación de cuota/categoría/SKU dentro de transacción con bloqueo de cliente y empresa, recibo idempotente por empresa y confirmación, auditoría por producto. Exportación de productos filtrada (hasta 5000, no truncada silenciosamente) con escape de fórmulas. No actualiza productos existentes; SKU ausente permitido; el recibo protege reintentos de la misma confirmación, no deduplica altas legítimas sin SKU. Pendientes: importación de presentaciones/categorías como ficheros independientes y validar descarga en MAUI, y acceso offline autorizado A5.

## Entrega 2.1-D — directorios CSV
Importación de altas de clientes comerciales y proveedores con tipo/documento opcional, plantilla propia, errores por fila, confirmación atómica, bloqueo compartido con escrituras de fichas, recibo idempotente por empresa/directorio y auditoría. Sin actualización masiva ni deducir identidad por nombre cuando no hay documento. Los códigos de documento se validan contra el maestro existente. Prueba operativa pendiente.

## Entrega 2.1-A5 — spike inicial de lectura temporal
Lectura de última consulta de catálogo en memoria MAUI, con tiempo acotado y sin escritura o almacenamiento privado persistente. Vista web local de la última página de productos bajo evento offline, sin recarga ni persistencia, independiente del circuito. La aceptación requiere ensayos en plataformas reales y resolver límites de reconexión y reapertura. Véase [estrategia offline](04-estrategia-offline.md).

## Mejora de plantillas de importación 2.1-D
Plantillas Excel (.xlsx) de una hoja con cabecera por celda, ancho de columnas y valores de referencia como texto, para productos, clientes y proveedores. El archivo puede subirse directamente: conversión acotada a CSV en API y posterior previsualización, confirmación y validación transaccional existentes. CSV compatible con coma, punto y coma, tabulador y directiva opcional sep=; de Excel; estados Sí/No, Verdadero/Falso y formatos booleanos anteriores. No se evalúan fórmulas, ni se abren relaciones externas; se mantienen límites de tamaño y filas. Sin migración ni dependencia externa. Verificación de apertura/descarga en Excel y MAUI pendiente de prueba local.

**Refinamiento de plantillas:** listas dinámicas de categorías activas del tenant, unidades con descripciones y tipos de documento del catálogo del sistema, en hoja auxiliar oculta (solo datos de la hoja Datos se importan). Se mantienen los códigos CSV históricos. Una categoría vacía se registra como NULL y se informa de la cantidad sin categoría antes de confirmar; una categoría inexistente o archivada bloquea la fila. Sin migración.

**Exportación comercial del catálogo:** pestañas independientes, filtros de búsqueda/categoría/estado, resumen del tenant y vista previa paginada (hasta 5.000 coincidencias; si se supera, exige refinar). Selección individual o total y descarga directa XLSX/CSV con precio base, porcentaje, precio con impuestos (vacío si pendiente), unidades descriptivas y estado. El servidor revalida el conjunto y hash de vista previa y la selección antes de exportar; conserva la API CSV anterior, permisos y aislamiento. El informe no sustituye una plantilla de alta ni es un documento fiscal. Sin migración. Prueba de descarga en MAUI pendiente.


## Refuerzo transversal — gestión de roles antes de 2.2 (0022)

Ciclo de vida de perfiles personalizados, archivo protegido y múltiples roles por usuario sin duplicar plazas. Ver [permisos operativos](03-permisos-operativos.md). Validación de CI y prueba local pendientes del cierre de este cambio; sin adelantar permisos de módulos aún no implementados.

**Simplificación del RBAC (0023):** se retira el perfil transitorio de administrador de consulta introducido por 0014. Reasignación conservadora a Consulta, revocación y auditoría; no se modifican las migraciones ya aplicadas ni los perfiles personalizados. Ver [permisos operativos](03-permisos-operativos.md).

**Mejora de UX y ciclo de vida (0024):** editor/confirmación en diálogo, duplicado con nombre sugerido único, recuentos de asociaciones, eliminación física solo de perfiles personalizados sin rastro de uso, archivo para el resto. Registro permanente de uso y validación transaccional; ver [permisos operativos](03-permisos-operativos.md).

## Entrega integrada 2.2–2.5 — primer flujo comercial (0025)

- 2.2: almacén inicial, configuración por producto de lote/caducidad, recepción individual en unidad base o presentación, libro de movimientos, ajustes con motivo, bloqueos de lote y disponibilidad FEFO. Saldo histórico positivo se migra como apertura sin inventar lote; negativos/positivos sin unidad abortan el preflight. El campo legado no se actualiza.
- 2.3: pedido confirmado con reserva FEFO bajo bloqueo de cliente/tenant, preparación, entregas parciales, cancelación de reservas y devoluciones completas de entregas sin cobro. Precios, impuestos, descuento y recargo por línea validados y persistidos; precio desde catálogo. No hay picking avanzado ni flujo logístico externo.
- 2.4: albarán comercial no fiscal numerado por tenant/serie/año, snapshots de emisor/receptor, productos, lotes, importes y detalle impositivo. PDF básico paginado, devolución mediante documento compensatorio, cobros parciales sin exceder saldo. No emite facturas ni procesa pagos reales. Devolución de mercancía apta únicamente; devolución parcial, reembolso y replanificación de lotes no implementados en este primer corte.
- 2.5: indicadores reales acumulados y exportación filtrada por fechas/estado, XLSX dos hojas o dos CSV, con cabeceras por tipo impositivo, líneas, lotes y cobros; límites explícitos de 5.000 documentos, 20.000 líneas y 100 tipos impositivos. Piloto de asesoría y validación visual pendientes.
- Permisos delegables por área, autorización bajo bloqueo, idempotencia por operación, actor y payload; resúmenes y exportación exigen permisos de datos de origen. UI compartida responsive. El MVP no se declara cerrado: quedan pruebas visuales, piloto real, borradores persistentes offline, reapertura/reconexión por plataforma, alcance de devoluciones y revisión de límites operativos.

**Refinamiento operativo de navegación:** Inventario separado en Existencias, Recepciones, Lotes y caducidad y Movimientos, con acceso por permisos y estado independiente de cada búsqueda/página. Los lotes y movimientos se consultan en servidor sobre todo el tenant, sin limitarse a productos visibles; la API anterior agregada se conserva por compatibilidad. Tamaños 10/25/50/100, totales y orden determinista en existencias, lotes, movimientos, pedidos, albaranes y cobros; el saldo de cobro se calcula sobre todas las operaciones. Líneas de documentos/pedidos y borradores acotados se paginan localmente conservando cantidades. Sin migración, ni modificación de autorización o persistencia offline.

**Paginador común:** navegación numerada con extremos y elipsis, anterior/siguiente y salto directo por número de página; tamaños 10/25/50/100. Catálogo de productos (consulta server-side) y categorías (local sobre las categorías ya cargadas para formularios), junto con grillas operativas. Las instantáneas temporales offline de catálogo mantienen el máximo de 25 productos y la identidad de la página/tamaño consultados; sin navegación offline adicional ni persistencia privada. Sin migración.

**Configuración independiente de existencias (0026):** código de lote y caducidad son requisitos comerciales separados (ninguno, solo código, solo fecha, ambos). La API valida cada requisito, rechaza caducidades vencidas y evita activar un requisito incompatible con saldos positivos anteriores. Sin código externo, el saldo conserva su ID técnico y se distingue por fecha cuando existe; FEFO, reservas, movimientos y documentos conservan esa trazabilidad. Recepciones muestran obligatorio/opcional según el producto, y movimientos/entregas indican la fecha cuando corresponda. Sin cambios automáticos de preferencias existentes.

### Estándar transversal de paginación de grillas

- Todas las grillas Blazor existentes y futuras utilizan `App.Shared/Components/GridPaginator.razor`: 25 filas iniciales, tamaños 10/25/50/100, rango y total, anterior/siguiente, páginas numeradas, elipsis y salto directo en listados largos. Misma apariencia clara/oscura y adaptable en Web y MAUI.
- Paginación de servidor para directorios, catálogo operativo, inventario, operaciones y listados administrativos con crecimiento: filtros antes de paginar, orden estable, total real y límite de 100 filas por petición, respetando permisos y aislamiento tenant. Las solicitudes SaaS pendientes también se paginan.
- Paginación local en conjuntos acotados y catálogos auxiliares ya cargados (presentaciones, catálogo de roles necesario para asignaciones, categorías, vistas de revisión y selección de exportación). Cambiar de página no modifica la selección ni limita las filas que se importan/exportan. El filtro y el tamaño reinician la página; tras una modificación se ajusta la página si deja de existir.
- En modo sin conexión se pagina únicamente el conjunto local autorizado; no se simula el total remoto ni se amplía la cobertura de caché. Los listados estáticos de emergencia sin runtime Blazor conservan su límite de snapshot.
- Criterio de aceptación: navegar directamente a páginas intermedias/finales, cambiar tamaño y buscar a través de todo el conjunto, comprobar estados vacíos, permisos, selección persistente y diseño responsive.

## Recepciones documentales y grillas de trabajo (0030)

- Pedidos y recepciones: grillas a ancho completo, filtrado local, paginador común, cantidades editables y resumen de todas las líneas. Adaptación a tarjetas en contenedores estrechos.
- Recepción multilónea de hasta 100 líneas, con proveedor, referencia, lotes, caducidades, equivalencias, borrador y confirmación atómica; historial paginado y detalle. Referencias repetidas requieren confirmación explícita de entrega parcial.

## Ampliación 2.4–2.7: documentos, analítica, mostrador y alertas

- **2.4:** PDF A4 con cabecera repetida, emisor/receptor, detalle tabular, lotes, desglose de impuestos y total; logo JPEG RGB estándar de hasta 512 KB / 1200 px configurable por empresa desde Mis empresas, snapshot por documento al emitir. Sin factura ni ticket fiscal. Documentos anteriores conservan la ausencia de imagen; no se reescriben.
- **2.5:** dashboard de hoy, mes y año con ventas netas (incluye devoluciones), total con impuestos, cobros por fecha de cobro, albaranes y principales productos por nombre de snapshot; no es contabilidad fiscal ni conciliación de caja. La exportación sigue separada con fechas/estado. Pendientes: filtros personalizados, clientes principales y piloto de asesoría.
- **2.6:** venta directa para cliente registrado con datos completos; sobre borrador guardado, reserva FEFO, entrega, albarán y registro de cobro completo en una misma transacción idempotente. Ante error se conserva el borrador y no se modifica stock. No procesa pagos ni sustituye factura. No se inventan NIF para compradores anónimos. Venta anónima interna implementada en serie VTA, sin cliente ficticio, con referencia fiscal externa obligatoria y sin recargo de equivalencia. Pendientes: modo tienda/mixto configurable, hardware y caja; la emisión de factura simplificada y la integración fiscal requieren iniciativa específica.
- **2.7:** primer corte de alertas internas: BackgroundService .NET alojado en API, revisión cada cinco minutos, exclusión mutua PostgreSQL, alertas persistentes sin duplicados de agotamiento de stock disponible y lotes caducados/próximos a caducar (30 días); resolución automática al desaparecer condición, lista paginada limitada al tenant y permiso de inventario. Configuración `Operations:InventoryAlertsEnabled`. Migración 0032: mínimo disponible por producto, horizonte de caducidad por empresa y correo opcional a propietarios/administradores verificados con permiso. Cola persistente diaria, bloqueo de reclamación y cinco intentos; ambos BackgroundService se ejecutan en la API, sin despliegue independiente. Pendientes: bandeja por usuario, push, conciliación de caja y validación local/piloto; separar el proceso solo si una necesidad de escalado lo justifica.
- No se declara cerrado el MVP hasta pasar pruebas de integración y el piloto. La venta directa exige conexión y permisos de pedidos/albaranes/cobros, sin prometer procesamiento offline.

### Dashboard inicial y catálogo de aplicaciones
- `/main` muestra el resumen de la empresa activa: ventas netas, cobros, documentos de venta y venta neta media, pedidos del período no cancelados, gráfico por horas/días/meses (hoy/mes/año), productos por importe neto y alertas actuales. El gráfico distingue ventas con impuestos y cobros por fecha; incluye devoluciones y negativos, sin cifras simuladas. El acceso a ventas exige conjuntamente `reports.read`, `delivery_notes.read` y `collections.read`; pedidos e inventario tienen endpoints agregados independientes con sus respectivos permisos. El calendario es Europe/Madrid.
- `/applications` concentra módulos y configuración según acceso; enlaces de escritorio y móvil. SaaS y suscripción restringida mantienen sus pantallas, sin consulta de ventas del tenant. Accesos rápidos a nuevo pedido/venta y recepciones solo si reúnen permisos. Sin nueva dependencia gráfica ni cambio de esquema.
- Recarga al cambiar empresa, identidad o permisos relevantes; respuestas anteriores descartadas. Sin caché privada persistente: una consulta fallida muestra estado no disponible, nunca importes de otra empresa ni ceros ficticios. Validar visualmente móvil/desktop/Web, temas y desconexión.

### Informes comerciales: visualización y consulta paginada
- Ventas, Productos, Cobros y Exportaciones en pestañas. Períodos hoy, semana, mes, año y fechas personalizadas (máximo 367 días inclusivos); el agrupamiento por hora, día o mes limita la extensión del gráfico. Barras/líneas, selección de punto, tabla exacta paginada; componentes Blazor reutilizados en dashboard e informes, sin paquete gráfico adicional.
- Ranking por importe neto o cantidad neta en una única unidad base, incluye devoluciones. Top 5/10/20, búsqueda por nombre/SKU y categoría histórica textual, modal paginado de resultados. La identidad de producto y sus snapshots comerciales (nombre, SKU, categoría y unidad) se preservan; si difieren, aparecen como registros históricos separados. Consultas acotadas por tenant, rango y permisos `reports.read`, `delivery_notes.read`, `collections.read`.
- Cobros por fecha y medio de pago; saldo actual global de documentos vigentes (excluye devueltos), no diferencia entre ventas netas y cobros del período. Exportación CSV/XLSX conserva permisos y límites. No se crean datos ficticios ni nuevas migraciones; validación visual y offline integral pendientes.


### Flujo de entrega, albaranes y cobros
- Tras confirmar la entrega parcial/completa o venta directa, se usa el ID de documento devuelto por la API (también en reintentos idempotentes) para mostrar un modal de operación completada, PDF, detalle y cobro sin salir de Pedidos; no se selecciona arbitrariamente el último albarán.
- Lista de documentos con estado de cobro y saldo, acción directa de cobro y detalle modal en pestañas Resumen, Productos y Cobros. Lectura agregada paginada bajo permisos de albaranes y cobros, acotada al tenant; el listado sin permiso de cobros no expone saldos. Devueltos no admiten cobro.
- Componente compartido CommercialPaymentDialog: importe completo/parcial, medio y referencia, validación de dos decimales y saldo; confirmación general y operación idempotente. Se conservan los medios existentes (efectivo, tarjeta, transferencia, otro; Bizum manual puede anotarse como referencia en Otro). No se inicia un cargo ni se automatiza conciliación. No hay migración ni cambios en fiscalidad; validación visual y conexión real pendientes.

- Corrección de ciclo de vida de los modales: los diálogos de detalle/entrega y cobro permanecen montados y cierran su referencia mediante la propiedad `Visible`. Volver desde cobro directo recupera el listado; desde detalle o entrega recupera esa vista, sin registrar importe. Al reabrir el formulario se reinician los campos. Validar visualmente aperturas/cierres repetidos y cambio de empresa.

### Exportación profesional de informes de gestión
- Centro de exportaciones con Excel ejecutivo (dashboard y gráficos nativos editables), Excel de datos (tablas/filtrado), asesoría (contrato histórico CSV y XLSX con mejor formato) y resumen PDF imprimible. Selección de período y secciones (ventas, productos, clientes, cobros, documentos, líneas, impuestos, inventario/caducidad y proveedores/recepciones). El dashboard incorpora las hojas fuente de sus gráficos; PDF resume las secciones y limita rankings, no sustituye el detalle Excel.
- Ventas y devoluciones por emisión, cobros por fecha real de pago (incluidos pagos de documentos de otros períodos), saldo pendiente global vigente, stock/lotes como foto actual, recepciones confirmadas por fecha. Datos comerciales leídos en una instantánea PostgreSQL repeatable-read y restringidos al tenant; inventario y proveedores exigen sus permisos adicionales. Límites de 5.000 documentos, productos o recepciones y 20.000 líneas, lotes o cobros, sin truncar tablas. Sin estimar margen ni coste de compras. Sin facturas fiscales, migraciones ni servicios externos.
- Validación: abrir en Excel/LibreOffice, comprobar filtros y gráficos editables, datos cero y devoluciones, fechas Europe/Madrid, permisos y conciliación. Preferencias de exportación persistentes y formatos de importación específicos de asesorías quedan pendientes.

### Consolidación arquitectónica previa a la siguiente fase
- Contraste DDL local con nombres de tablas de DB.SQL y migraciones 0001–0032; 63 coinciden. El dump no incluye el diario técnico de migraciones. No se cambia el esquema ni se da por verificada su equivalencia completa.
- Reglas comerciales puras en Domain; contratos y validación de comandos en Application; SQL y transacciones en Infrastructure, con OperationsStore dividido por responsabilidad. Conserva endpoints, DTOs y permisos multi-tenant. Véase [ADR 0005](../../adr/0005-domain-consolidation.md).
- Las pruebas de dominio no sustituyen integración PostgreSQL. Casos de uso transaccionales de mayor granularidad, suscripciones y administración se evolucionarán cuando se requiera; sin reescritura ni duplicación de entidades técnicas.

## 2.8–2.10 — Consolidación y aceptación

- **2.8, recuperación persistente (primer incremento):** registro de una escritura pendiente por usuario/tenant, compartido entre módulos. Antes de enviar el POST se persiste el identificador original y el payload acotado (128 KiB). Web: IndexedDB transaccional, contenido cifrado y autenticado mediante Data Protection del servidor, propósito ligado a identidad y empresa; MAUI: archivo privado AES-GCM con clave en SecureStorage. Tras reapertura autenticada se pide reintento explícito y la API revalida autorización/versión/idempotencia. No guardar tokens en IndexedDB, no sobrescribir una solicitud pendiente. Sin confirmación offline. Persistencia de claves de servidor, comportamiento real de Web/MAUI, recuperación de errores de almacenamiento y edición íntegra desconectada siguen pendientes. El circuito Blazor Server no se convierte en WASM.
- **2.9:** migración 0033: devolución parcial por línea/lote, solo mercancía apta, con validación de unidad y saldo de devolución, documento compensatorio independiente y redondeo acumulativo contra el snapshot original. Reembolso comercial registrado como cobro negativo vinculado a la devolución, solo por el exceso sobre el nuevo saldo exigible, con confirmación de importe/medio y permisos de cobro. No se ejecutan pagos bancarios. Informes y saldo pendiente consideran compensaciones y reembolsos. Exportación añade columnas de saldo exigible e importe compensado al final del contrato.
- **2.10:** ampliar pruebas de redondeo, reintento, aislamiento, devolución y estado de cobros. La aceptación del propietario, prueba piloto, Web/MAUI real, pérdida de conexión y reinicio, SMTP y asesoría no se marcan como aprobadas por CI. No declarar Fase 02 cerrada sin evidencias.

### Homologación de Application (ADR 0006)

Organización física por funcionalidad, con DTOs, interfaces, validaciones y servicios donde corresponda; sin carpetas vacías. Se conservan namespaces, contratos y puertos existentes. Sin cambios de lógica o migración. No altera los pendientes de offline y aceptación. Véase [ADR 0006](../../adr/0006-application-feature-organization.md).

- Refinamiento de interfaz: Alertas de inventario y Venta directa/mostrador usan bloques responsivos con controles y textos de ayuda separados, estados de alertas por severidad y explicación contextual de los requisitos pendientes para registrar una venta. Sin alterar permisos, disponibilidad, validaciones, persistencia ni alcance fiscal.

- Claridad de trazabilidad en la interfaz: componente compartido para lotes de pedidos, albaranes, devoluciones y gestión de lote, con código, caducidad y cantidad base etiquetados por separado. En pedidos se muestra la equivalencia de la presentación y la ausencia de reservas pendientes; se conserva individualmente cada lote y la información sin código/caducidad. No cambia la reserva FEFO, los datos, el PDF ni los formatos de exportación.

- Homologación de nomenclatura del host multiplataforma: `App/ClickGest.App.Native/ClickGest.App.Native.csproj`, namespace y recurso Aspire `app-native`; mismo proyecto para Windows, MacCatalyst, Android e iOS. Se conservan ApplicationId, configuración MAUI, claves de almacenamiento y TFM. No introduce instalador MSIX ni acredita validación nativa real; pendiente comprobar compilación y arranque con los workloads correspondientes y recuperación de datos locales.

- Distribución privada: flujo separado para generar MSIX Windows x64 y APK Android de prueba, con identidad aislada, firma temporal y conexión a API local por loopback/ADB reverse. Guía: [instaladores nativos](../../guias/instaladores-nativos.md). Pendiente instalación y ejecución en dispositivos reales; no es una distribución de producción ni modifica la BD.

- Experiencia por canal: login nativo directo y recuperación de sesión existente; alta, enlaces de correo y suscripciones gestionados en web. Área autenticada de descargas con Windows configurable (QA solo Development) y Android reservado para Google Play. Sin publicación comercial, cambios de permisos ni migraciones; aceptación en dispositivo real pendiente. Véase [guía](../../guias/instaladores-nativos.md).

- Distribución y compatibilidad: migración 0034, historial de versiones por plataforma/canal y observaciones agregadas, panel exclusivo SaaS, aviso nativo (obligatoriedad opt-in con recuperación del diario) y generador App Installer. Google Play sigue pendiente de publicación y prueba real; conservar contratos de API compatibles y validar actualización con firma definitiva. Véase [guía](../../guias/instaladores-nativos.md).


**Seguridad offline — refuerzo 2.8:** anillo Data Protection persistente configurable con PFX, migración transaccional IndexedDB v2 a clave seudonimizada y catálogo MAUI temporal cifrado con clave volátil. Sin cierre de A5: no hay reapertura privada Web offline ni sincronización incremental o edición desconectada completa; véase [estrategia offline](04-estrategia-offline.md).


**Actualización tecnológica .NET 11 (ADR 0007):** SDK fijado para compilación reproducible, proyectos web/API/MAUI, dependencias Microsoft, Docker y scripts/CI. No cambia el alcance del MVP, migraciones SQL, permisos ni checklist histórico. Validación de actualización y ejecución real de instaladores en dispositivos sigue pendiente; no confundir artefactos CI con prueba de actualización sobre una instalación previa.
