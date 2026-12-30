# Fase 02 — Criterios de aceptación

Checklist nuevo: todo pendiente. Validación SaaS comunicada por el propietario el 27/12/2026; no sustituye [evidencia operativa de Fase 01](../fase-00-01/04-validacion-operativa.md). CI de referencia anterior a esta planificación: 47 pruebas verdes (11 unitarias, 15 integración, 21 funcionales), [ejecución PR #33](https://github.com/Dark762/ClickGest/actions/runs/52137457412). Revalidar la entrega actual.

## Primer corte 2.1-A
- [ ] Migraciones ejecutadas sobre PostgreSQL nuevo y copia representativa, reejecución segura, preflight y datos históricos conservados.
- [ ] Alta, consulta, filtro, edición, archivo y reactivación de categorías/productos con validaciones de SKU, unidad, precio, impuesto y referencias del tenant.
- [ ] Porcentaje de impuesto decimal 0–100, hasta dos decimales, persistido sin redondeo silencioso y conservado al editar/reactivar; migración preserva enteros históricos y NULL.
- [ ] SKU opcional: altas sin referencia, edición y borrado de la referencia, búsqueda por nombre; SKU informado duplicado dentro de empresa rechazado y permitido en otra; normalización y SKU legados documentados.
- [ ] Cupo de producto coherente con pantalla de suscripción, incluido archivado; concurrencia alta/importación/downgrade sin exceder plan.
- [ ] Autorización API por contexto y permiso, miembro sin permiso y operador SaaS sin tenant no acceden; pruebas directas cruzadas.
- [ ] UI intuitiva en claro/oscuro/sistema, teclado, móvil, errores comprensibles, sin métricas inventadas; sin editar stock.
- [ ] Auditar cambios sin secretos ni datos excesivos.
- [ ] Spike offline con decisión y prueba real por plataforma; documentar alcance comprobado. No declarar 2.1 completa sin lectura local autorizada y reconexión aplicable; borradores solo según política aprobada.
- [ ] CI verde con pruebas nuevas y regresiones de SaaS; revisión de diff y aprobación funcional del propietario.

## Resto de 2.1
- [ ] Presentaciones/unidades con conversión positiva y código de barras único cuando informado; precios básicos coherentes.
- [ ] Clientes comerciales y proveedores no confundidos con clientes SaaS; validaciones adecuadas de datos.
- [ ] Importación previsualizada, errores por fila, confirmación atómica e idempotencia, cuota y seguridad en ficheros.

## Cierre integral de Fase 02
- [ ] Recepción confirmada una vez, stock conciliado y lotes/caducidad FEFO, reservas transaccionales.
- [ ] Pedido → preparación → entrega parcial/completa → devolución/cancelación sin pérdidas ni stock negativo indebido.
- [ ] Serie concurrente y snapshots consistentes; albarán PDF inequívocamente no fiscal y cobros parciales/saldo auditables.
- [ ] CSV/XLSX con cabeceras y líneas conciliables, impuesto/recargo configurado, filtros y piloto real con asesoría.
- [ ] Dashboard con datos reales y permisos, sin exponer costes/cobros no autorizados.
- [ ] Recuperación offline probada en las plataformas correspondientes y matrices de autorización, regresión y concurrencia completas.
- [ ] Prueba piloto del flujo con mayorista; ausencia de claims fiscales, controles operativos de despliegue verificados antes de oferta comercial.

Referencia: [especificación maestra](../../CLICKGEST_PROMPT_MAESTRO.md). Cada cierre requiere evidencia fechada y commit, no solo checklist marcado.

## Prueba integral 0025 — guía para propietario

1. Aplicar migraciones con backup, iniciar sesión de nuevo como propietario y completar identificación y dirección de empresa y cliente comercial.
2. Crear proveedor y producto con unidad, precio, impuesto y una presentación. Activar lote/caducidad desde Inventario. Recepcionar dos lotes con fechas distintas; comprobar equivalencia y saldo, ajustar con motivo y bloquear/desbloquear sin reservas.
3. Crear pedido con cantidades/descuento permitido y verificar reserva FEFO. Preparar, confirmar parte y luego el resto. Consultar saldos; cancelar otro pedido reservado. Intentar exceder stock y entregar lote caducado. Confirmación repetida debe devolver mismo resultado.
4. Revisar PDF no fiscal, serie, desglose por línea, emisor/receptor, lotes e importes; registrar cobro parcial, intentar exceso; devolver un segundo albarán sin cobro cuando toda la mercancía sea apta. Verificar documento compensatorio y saldo físico.
5. Exportar Excel y ambos CSV por fechas/estado; conciliar cabeceras, líneas, impuestos, cobros y dashboard. Repetir con otra empresa y roles de consulta, comprobar que ningún dato ajeno está accesible.
6. Cortar conexión antes/durante confirmación y reintentar la misma solicitud en la misma vista. No probar como si hubiera escritura offline confirmada; el motor persistente y operación desconectada completa aún son pendientes. Verificar Web y MAUI real, claro/oscuro, equipos pequeños y piloto con asesoría.

### Navegación y paginación operativa
- Cambiar entre las cuatro pestañas de Inventario con permisos aplicados; volver a una pestaña conserva búsqueda y página durante la visita.
- Buscar por nombre/referencia y, en lotes y movimientos, por código de lote. El total debe corresponder al filtro; avanzar y retroceder sin depender de la página de existencias.
- Cambiar el tamaño de página (10/25/50/100), comprobar primera/última y rangos vacíos; IDs sin duplicación con datos estables. Una solicitud de tamaño inválido debe rechazarse y el tenant ajeno nunca aparecer.
- En cobros, las páginas no alteran importe cobrado ni pendiente. En pedidos, las cantidades de entrega de todas las páginas se mantienen y se envían juntas.

- Paginador común de Catálogo y Operaciones: saltar desde la primera a una página intermedia o última con números/entrada directa; elipsis no interactiva y página actual destacada; cambiar filas regresa a primera. Verificar filtros, último rango tras archivar y estado vacío. En catálogo offline no se habilita navegación adicional ni se amplía el límite temporal de 25 productos.

- Configurar código de lote y fecha de caducidad por separado; comprobar las cuatro combinaciones y que marcar/desmarcar uno no cambia el otro. Solo fecha: recepción sin código, fechas distintas generan saldos separados y FEFO prioriza la más próxima; solo código: recepción sin fecha. Validar rechazo de campos obligatorios ausentes y existencias incompatibles al activar requisitos; no borrar datos históricos al desactivarlos.

### Estándar transversal de paginación de grillas

- Todas las grillas Blazor existentes y futuras utilizan `App.Shared/Components/GridPaginator.razor`: 25 filas iniciales, tamaños 10/25/50/100, rango y total, anterior/siguiente, páginas numeradas, elipsis y salto directo en listados largos. Misma apariencia clara/oscura y adaptable en Web y MAUI.
- Paginación de servidor para directorios, catálogo operativo, inventario, operaciones y listados administrativos con crecimiento: filtros antes de paginar, orden estable, total real y límite de 100 filas por petición, respetando permisos y aislamiento tenant. Las solicitudes SaaS pendientes también se paginan.
- Paginación local en conjuntos acotados y catálogos auxiliares ya cargados (presentaciones, catálogo de roles necesario para asignaciones, categorías, vistas de revisión y selección de exportación). Cambiar de página no modifica la selección ni limita las filas que se importan/exportan. El filtro y el tamaño reinician la página; tras una modificación se ajusta la página si deja de existir.
- En modo sin conexión se pagina únicamente el conjunto local autorizado; no se simula el total remoto ni se amplía la cobertura de caché. Los listados estáticos de emergencia sin runtime Blazor conservan su límite de snapshot.
- Criterio de aceptación: navegar directamente a páginas intermedias/finales, cambiar tamaño y buscar a través de todo el conjunto, comprobar estados vacíos, permisos, selección persistente y diseño responsive.

### Ayuda contextual, estados y calendario comercial
- Reutilizar `ContextHelp.razor` en conceptos de negocio no evidentes y estados operativos: icono de información con explicación concisa, accesible mediante ratón, teclado y toque. No repetir texto decorativo ni sustituir validaciones; usar lenguaje consistente con los futuros tutoriales.
- Lotes: existencia física, cantidad reservada y disponibilidad real calculada en PostgreSQL con los mismos filtros de producto, control, bloqueo y vencimiento del inventario. Mostrar estados descriptivos con ayuda (disponible, reservado, próximo a caducar en 30 días, caducado, bloqueado, agotado, control incompleto, producto archivado y no disponible). Priorizar estados restrictivos. Sin alterar la trazabilidad de movimientos ni permitir vender mercancía no elegible.
- Instantes técnicos y de auditoría se conservan en UTC (PostgreSQL timestamptz). Presentación al usuario y calendario comercial de la primera región: Europe/Madrid (España peninsular), con conversión automática CET/CEST mediante `BusinessTime`. Fechas civiles de caducidad no se desplazan. La selección de un último día de vigencia nuevo vence a medianoche local del día siguiente; no reescribir vencimientos históricos. Los PDF comerciales muestran hora española y las exportaciones conservan la columna UTC para integraciones y añaden una columna local con desfase. No depender del huso del servidor ni del dispositivo. Canarias y otras regiones requieren una futura preferencia territorial explícita.
- Verificar ayuda accesible, estados y disponibilidad en lotes, además de cambios de fecha alrededor de medianoche y horario de verano/invierno.

### Recepciones: presentación del formulario y confirmación

- Formulario compartido en Web/MAUI, no asistente: proveedor/referencia, producto/presentación/cantidad y lote/caducidad en bloques diferenciados, con resumen previo en unidad base y acciones de confirmación/limpieza. En pantallas estrechas los bloques y resumen se apilan; comprobar con temas claro, oscuro y sistema.
- Seleccionar proveedor desde un único campo desplegable con búsqueda integrada en servidor por nombre, documento o correo, filtrada por empresa activa y estado activo (`/api/tenant/parties/suppliers`). Mostrar coincidencias mientras se escribe, documento para distinguir proveedores homónimos, total real, carga, errores, ausencia de coincidencias y carga de más resultados en bloques de 25; no limitar al primer millar. Buscar producto por nombre o SKU en servidor, con Enter o Buscar, limpiar búsqueda, resultado vacío y navegación anterior/siguiente únicamente cuando corresponda al selector acotado de 100 productos. Las grillas siguen usando el paginador común.
- Comprobar que abrir y filtrar no sustituye al proveedor elegido, solo cambia al seleccionar una coincidencia o quitar la selección; buscar por nombre/documento/correo más allá de la primera página, no mostrar archivados ni proveedores de otros tenants y no recuperar resultados obsoletos al teclear rápido. El selector es navegable con teclado y se cierra al elegir o pulsar Escape; al cambiar producto se reinician presentación, código y caducidad; los requisitos de lote y caducidad son independientes. Elegir 2 presentaciones con factor 6 y comprobar 12 unidades base en resumen e inventario; probar cantidad fraccionaria, vacía, cero, negativa, conversión con más de seis decimales y fecha de caducidad igual o anterior a hoy.
- Limpiar el formulario restaura la selección y cantidad inicial sin crear movimientos. Confirmar registra mediante la operación existente; si el resultado queda incierto, bloquear edición y conservar el mismo identificador al reintentar. No confirmar recepción offline ni modificar permisos o datos históricos. Verificar los resultados en Existencias y Movimientos.


### Gestión de lotes: ajustes y bloqueo

- Abrir la gestión junto a la fila del lote seleccionado, mostrando su estado, código, caducidad, existencia física, reserva y disponibilidad. Separar visualmente el ajuste de existencias del bloqueo/desbloqueo, con iconografía, acciones alineadas y motivos independientes; verificar en Web/MAUI, temas claro/oscuro y pantalla estrecha.
- Elegir Entrada o Salida explícitamente y una cantidad positiva en unidad base (hasta seis decimales). Mostrar la existencia y disponibilidad estimadas antes de confirmar, sin permitir consumir reservas; la recepción de proveedor continúa en Recepciones.
- Bloquear impide nuevas reservas sin modificar existencia física; requiere motivo y ausencia de reservas. Desbloquear también requiere motivo y no elimina controles de caducidad, producto archivado o trazabilidad incompleta. Explicar por qué no se puede bloquear si hay reservas.
- Las estimaciones se basan en la información cargada y no sustituyen las validaciones del servidor ni el registro de auditoría. Verificar cambios concurrentes, permisos, refresco, reintento con el mismo identificador y ausencia de confirmaciones offline. No alterar los movimientos ni el modelo de datos histórico.


### Precisión de cantidades por unidad de medida

- Regla compartida `StockQuantity`: unidad, caja, paquete, botella y palé solo admiten cantidades enteras; kg, g, l, ml y m admiten hasta tres decimales. La presentación es un formato completo (cantidad entera); su equivalencia en la unidad base y la conversión resultante deben respetar la precisión base, sin redondear. Plantillas, importaciones y exportaciones del catálogo reconocen las mismas unidades y etiquetas (las plantillas actuales no incluyen stock).
- Verificar recepciones, ajustes, creación y reservas FEFO de pedidos, entregas parciales, albaranes y sus previsualizaciones: 0,9 unidades se rechaza, 0,850 litros se admite, 0,8501 litros se rechaza. Los límites de precio e impuesto no cambian. Validación autoritativa por tenant, incluso al reintentar operaciones tras pérdida de conexión. Devoluciones completas revierten las cantidades históricas exactas, sin editar el documento original.
- Migración 0028 amplía únicamente el conjunto de formatos permitidos; no altera la escala ni reescribe existencias, reservas, equivalencias o documentos históricos. Si existe una fracción histórica incompatible, mostrar la existencia original y limitar la nueva disponibilidad a incrementos válidos por lote, sin ajustar el saldo. No reactivar una presentación inválida; corregir su equivalencia o archivarla. Los pedidos históricos con reservas incompatibles se pueden cancelar y volver a reservar; no se fuerzan entregas inválidas. La regularización de un saldo histórico incompatible debe tratarse como una operación explícita auditada, no como redondeo silencioso.


### Pedidos: creación, consulta y entrega

- Separar Pedidos (listado inicial) y Nuevo pedido (solo con permisos) en pestañas. El formulario distingue cliente, producto y resumen con base estimada sin impuestos; mantener borrador al cambiar pestaña, seleccionar cliente mediante búsqueda paginada del directorio activo y recalcular equivalencia según unidad. Confirmar reserva desde el resumen y regresar al listado. No crear ni reservar hasta confirmar en servidor.
- Abrir Ver pedido en diálogo compartido Web/MAUI, sin desplazar el listado. Mostrar estado, cantidades pedidas/entregadas/pendientes, lotes reservados, cantidad que se entrega ahora, acciones del estado y paginador común. Comprobar cierre, actualización, adaptación estrecha y claro/oscuro.
- Mostrar requisitos de datos de empresa y cliente antes de confirmar el albarán, sin exponer sus datos fiscales por el endpoint de pedidos. El servidor revalida esos requisitos dentro de la transacción; si faltan, informar qué campos y entidad deben completarse. Mostrar en el diálogo errores, éxito, reintento con el mismo identificador y bloqueo ante datos desactualizados. Verificar entrega parcial, cero, unidad incorrecta, cancelación, falta de permisos, datos incompletos sin movimientos y posterior entrega correcta con albarán. No omitir validaciones de seguridad, stock o trazabilidad.

### Selector de producto en Nuevo pedido

- Un único selector con búsqueda integrada por nombre o SKU, carga automática al abrir y al escribir (debounce), resultados con nombre, SKU opcional, unidad y precio base sin impuestos; eliminar el formulario de búsqueda independiente y el segundo desplegable. Consultar el servidor con paginación de 100 productos activos elegibles y señal exacta de página adicional; no inventar total. Mantener el producto elegido al filtrar o cerrar, seleccionar explícitamente para cambiarlo y reiniciar presentación/cantidad/descuento/recargo si cambia. Al añadir una línea, limpiar selección para facilitar el producto siguiente sin perder el carrito. Verificar homónimos, SKU opcional, búsqueda más allá de la primera página, selección de presentación, permisos, cambio de empresa y desconexión. Sin cambios en reservas, precios autoritativos ni esquema de base de datos.

### Mensajes de resultado reutilizables
- `App.Shared/Components/FeedbackDialog.razor` y `FeedbackMessage` definen el patrón compartido de resultado de operación (éxito, información, advertencia y error), con título, motivo, contexto opcional y acción explícita. Usar en operaciones que terminan o fallan; conservar errores de campo, requisitos de datos, estados de carga y ayudas junto a sus controles. No mostrar resultados transitorios en una cabecera fuera de la vista.
- Primer corte: Pedidos, Inventario, Albaranes/cobros e Informes, incluido resultado sobre el diálogo de detalle de pedidos. Cerrar solo el aviso, no el formulario ni el detalle subyacente; comprobar temas claro/oscuro, dispositivos estrechos, teclado, foco y mensaje largo. Una reserva rechazada por stock insuficiente mantiene el borrador y no crea ni reserva ninguna línea. Confirmación correcta vuelve al listado y muestra resultado. Si se confirmó pero falló la actualización, distinguirlo de una operación no confirmada.
- Si se desconoce el resultado por desconexión/fallo de servidor, mantener el identificador original y el bloqueo de escrituras: reintentar desde el diálogo o cerrarlo temporalmente y recuperarlo mediante el aviso persistente, sin duplicar la operación. No introducir confirmaciones offline ni perder la operación pendiente por cerrar únicamente el mensaje. El componente queda disponible para extender a los demás módulos sin imponer modales a los errores de validación mientras se escribe.

## Confirmación de acciones (criterios transversales Fase 01/02)
- `App.Shared.Components.ConfirmationDialog` es el diálogo reutilizable previo a operaciones de escritura relevantes. Título, consecuencia, acción explícita y cancelación; color de alerta para acciones destructivas. No sustituye a `FeedbackDialog` (resultado posterior), las validaciones del servidor ni la autorización multi-tenant.
- Se utiliza en catálogo, presentaciones, clientes/proveedores, importaciones, inventario (recepción, configuración, ajustes, bloqueo), pedidos (quitar línea, confirmar, preparar, cancelar, entregar), albaranes (devolución, cobros), equipo (roles, invitaciones, revocar acceso), cuenta (datos, contraseña, sesiones), empresas, suscripción, administración SaaS y cancelación de transferencia. La transferencia de propiedad conserva sus pasos de revisión y comprobación de identidad.
- [ ] Confirmar que Cancelar no escribe ni descarta el formulario; Confirmar ejecuta una sola vez; una segunda solicitud concurrente se rechaza; cambiar sesión, empresa o ruta invalida la decisión pendiente.
- [ ] Verificar que la confirmación de entrega aparece por encima del detalle del pedido, y que el mensaje de resultado se muestra después. Un reintento de operación incierta conserva su identificador de idempotencia sin confirmación duplicada.
- [ ] Verificar teclado, lector de pantalla, tema claro/oscuro, tamaños móviles y escritorio; navegación, búsquedas, filtros, paginación, exportaciones y preferencias reversibles no requieren confirmación.

## Pedidos: disponibilidad y borradores (0029)
- [ ] Al seleccionar un producto se visualiza existencia física, reserva y disponibilidad real en unidad base, descontando las cantidades acumuladas en el pedido y convirtiendo presentaciones; avisar de insuficiencia sin impedir guardar el borrador.
- [ ] Borradores privados por empresa y usuario, paginados, editables y eliminables con confirmación. Autoguardar el cliente y cada alta/baja o cambio de cantidad de línea; estado de guardado visible, reintento idempotente y conflictos de versión sin sobrescritura silenciosa. Mostrar confirmación visual de guardado y permitir «Guardar borrador y salir» aunque falte stock: si ya está guardado, volver al listado sin escribir otra versión; si hay cambios pendientes, salir solo tras guardado confirmado; si la respuesta es incierta, reintentar la misma operación. Los borradores no aparecen como pedidos confirmados ni afectan al inventario.
- [ ] Confirmar por versión y en transacción: revalidar catálogo, cliente, cantidades, permisos y stock FEFO. Si falla, conservar borrador íntegro y no reservar; si tiene éxito, crear pedido y retirar borrador atómicamente. Verificar reintentos, borrado y aislamiento multiempresa.
- [ ] Verificar recuperación tras navegar, F5 y reinicio estando conectado. Si se pierde conexión, conservar solo el último estado guardado en servidor; advertir sobre cambios pendientes en memoria. No declarar persistencia offline privada completa hasta validar el modelo de seguridad de A5.

## Recepciones documentales y grillas (0030)

- [ ] Probar pedido y borrador con 20–100 líneas, edición de cantidad/descuento/recargo, filtro y navegación por páginas; subtotal de línea y total global no dependen de la página. Verificar cabecera fija y tarjetas responsivas en ambos temas.
- [ ] Recepción con múltiples productos, dos lotes del mismo producto y unidades enteras/fraccionarias: guardar, continuar, editar y eliminar borradores sin movimientos; confirmar todas las líneas de forma atómica; ante una línea inválida mantener el borrador y no mover stock. Reintento idempotente, aislamiento por tenant/autor, conflictos de versión, referencias repetidas y entrega parcial explícita.
- [ ] Historial filtrable por proveedor/referencia, paginado, estado y modal de detalle; lotes y movimientos correlacionados con recepción; confirmar que movimientos previos siguen accesibles sin reconstruir datos históricos.

## Ampliación 2.4–2.7: validación pendiente
- [ ] PDF de 1 y varias páginas, nombres largos, cantidades y totales, logo JPEG válido y rechazo de tipos/tamaños no admitidos; cambiar logo sin afectar documentos previos. Inspección visual e impresión A4.
- [ ] Dashboard por hoy/mes/año: mismas bases y totales que exportación del periodo, devoluciones negativas y cobros por fecha de pago; aislamiento tenant.
- [ ] Venta directa: fallo por stock insuficiente mantiene borrador; operación exitosa descuenta FEFO una vez, emite albarán no fiscal y registra un cobro completo; reintento idempotente y permisos cruzados.
- [ ] Alertas: generar falta de stock, caducidad próxima y vencida; verificar tras dos ciclos que no se duplican; resolver por recepción/cambio de estado; comprobar permisos y tenant. No se contabiliza email como implementado.
- [ ] Piloto Web/MAUI, evaluación de tienda anónima, fiscalidad y límites de conexión antes de declarar los bloques cerrados.

### Cierre técnico 2.6–2.7 (0032)
- [ ] Mostrador sin cliente: exigir referencia fiscal externa, comprobar serie VTA, stock, cobro, repetición idempotente y aislamiento; no emitir factura ni inventar NIF.
- [ ] Mínimo por producto (0 desactiva mínimo), caducidad configurable 1–365 días y alertas resueltas cuando cambia la condición. Correo optativo, un aviso diario por responsable autorizado, reintentos y recuperación tras reinicio; comprobar SMTP en Mailpit.
- [ ] Verificación manual Web/MAUI, piloto de asesoría y pruebas de conexión pendientes; no declarar offline operativo integral ni devoluciones parciales/reembolsos completados.

## 2.8–2.10 — Matriz de cierre pendiente de aceptación

- [ ] Web: cortar respuesta después de enviar una operación, refrescar y volver a autenticar; recuperar el mismo identificador desde el registro cifrado. Repetir entre pestañas, al cambiar tenant/usuario, reiniciar navegador y servidor con claves persistentes; probar indisponibilidad de IndexedDB.
- [ ] MAUI Mobile/Desktop: repetir con SecureStorage, cierre/reinicio, expiración y revocación. Probar límites, pérdida de clave/dispositivo y error de almacenamiento. Revalidación de permisos antes del reintento; ninguna confirmación offline.
- [ ] Devolución por lote con varias cantidades, presentaciones y redondeo; dos devoluciones sucesivas, exceso, duplicado, lote no apto, aislamiento, usuario sin permisos, reembolso incorrecto y cobro parcial/total. Validar saldo, exportación, documento original y stock.
- [ ] Probar devolución de mercancía no apta: rechazo sin afectar movimientos; gestión de mermas/incidencias será flujo específico. Reembolso es un registro de dinero ya devuelto, no orden bancaria.
- [ ] Verificar visualmente Web/MAUI y Mailpit, conciliación con asesoría, piloto y pruebas desconectadas de extremo a extremo. Registrar evidencia, plataforma y commit antes de cerrar.
