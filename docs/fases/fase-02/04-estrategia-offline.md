# Fase 02 — Estrategia offline incremental

## Estado real y decisión propuesta
La [guía actual](../../guias/apariencia-y-offline.md) describe preferencias locales y fallback público; Web usa Blazor Interactive Server, por lo que un circuito privado no es ejecutable tras perder conexión. MAUI ofrece UI empaquetada y almacenamiento seguro de credenciales, no un motor comercial offline terminado. No confundir caché visual con operación offline.

Desde el primer corte, realizar un spike de ejecución local de componentes operativos compartidos (WebAssembly/PWA para web según viabilidad técnica y MAUI Hybrid para móvil/escritorio), preservando autenticación web con cookie opaca y la autorización del servidor. No guardar JWT/refresh token en localStorage ni cachear respuestas API privadas indiscriminadamente mediante service worker. Validar amenaza de XSS, pérdida de equipo y aislamiento antes de activar persistencia privada. En MAUI considerar SQLite y protección de datos sensibles con mecanismos de plataforma; en web minimizar datos y evaluar almacenamiento y claves con límites explícitos. Sin nueva dependencia externa obligatoria.

## Comportamiento
| Operación | Desconectado | Reconexión |
| --- | --- | --- |
| Preferencias | Mantener opción local por plataforma | Sincronizar en base de datos |
| Catálogo/datos autorizados | Lectura local mínima tras sesión online y autorización offline válida; indicar antigüedad | Actualizar o invalidar según versión y permisos |
| Altas/ediciones permitidas | Borrador local cuando el slice lo soporte; no afirmar guardado servidor | Revalidar y confirmar o mostrar conflicto/cupo rechazado |
| Pedidos/recepción | Borrador si autorizado y soportado | Validación de stock, lotes, precios y duplicados central |
| Stock, serie, entrega, cobro | No confirmar operación definitiva sin servidor ni generar número definitivo local | Confirmación transaccional e idempotente |
| Registro, recuperación, invitación, cambio de permisos, planes | Requiere servidor | Reintentar con sesión y permisos vigentes |

Sin primer acceso offline ni cambio de empresa sin autorización previa verificable. Limitar ventana de acceso offline mediante lease acotada, diseñada y probada antes de publicar; revocación no puede conocerse instantáneamente sin conectividad. Al expirar, bloquear datos privados. Limpiar o aislar estado y claves al cerrar sesión/cambiar cuenta o empresa; no reutilizar borradores de otra identidad. Al recuperar conexión comprobar revocación y pertenencia antes de mostrar/sincronizar.

## Contrato de sincronización propuesto
Outbox local con operation_id UUID estable, identidad y empresa vinculadas, tipo, versión base, payload mínimo y estados borrador/pendiente/enviado/conflicto/rechazado. Inbox/registro de idempotencia servidor ligado a tenant y operación; reautorizar cada escritura, resolver duplicados y concurrencia dentro de transacción. No sobrescribir cambios ajenos silenciosamente. Pull incremental paginado por cursor/versiones con tombstones cuando corresponda. Considerar seguir offline solo en operaciones cuya sensibilidad y caducidad de permisos lo permitan.

## Entregas y prueba
2.1: spike y decisión documentada; primer módulo de lectura autorizada mínima y, cuando se valide, borradores de catálogo. 2.2–2.5: ampliar solo las operaciones correspondientes y probar recuperación; no posponer todo offline a Fase 3. Probar pérdida real de conectividad, refresco/reapertura, arranque sin sesión previa, vencimiento, logout, alternancia de empresas, sesión revocada al volver, cambio de plan/permisos, conflicto y reintento sin duplicación en web y plataformas MAUI soportadas. Si una plataforma no es viable aún, explicitar qué funciona y qué no; no declarar cierre offline ni prometer equivalencia sin evidencia.

## Corte 2.1-A: resultado de inspección y límite actual
El catálogo compartido usa AuthSession y el cliente HTTP autorizado, ligado a usuario y tenant esperados. NoStore en API; no hay almacenamiento privado persistente ni escrituras pendientes offline. Ante fallo de conexión se descartan listados sin confirmar y se exige recarga antes de reintentar una operación cuyo resultado es incierto. Esto no constituye operación offline. El proyecto Web dispone de App.Web.Client, pero el flujo privado sigue dependiendo de Interactive Server y el puente de sesión. El siguiente spike debe probar una vista ejecutable localmente, una autorización acotada y un contrato de almacenamiento seguro por plataforma antes de guardar datos privados. No reutilizar el service worker público como caché API. La aceptación A5 permanece pendiente, así como pruebas de desconexión Web/MAUI.

## Spike 2.1-A5 — lectura nativa en memoria (primer incremento)
En MAUI móvil/escritorio, tras consultar correctamente el catálogo, conservar temporalmente la última página (25 productos y hasta 250 categorías) en memoria del componente. Si falla el transporte al actualizar la misma consulta, ofrecer vista de solo lectura separada: fecha de captura y vencimiento, sin formulario, exportación ni cambios de stock. Ventana máxima de cinco minutos, nunca posterior al vencimiento del access token; comprobación de identidad, permiso, filtro y tiempo monotónico; limpiar al cambiar estado de autenticación, navegar, expirar o iniciar escritura. Una respuesta HTTP de autorización/error no habilita fallback. Para recuperar operación, consultar API de nuevo; no hay confirmaciones offline. No conservar al cerrar o reiniciar aplicación. No guardar datos privados en disco ni IndexedDB.

Web Interactive Server sigue sin ejecutar componentes privados desconectados. Como spike, una vista HTML local separada del circuito muestra hasta la última página (25 productos) tras el evento offline del navegador, ligada al marcador del componente, con ventana máxima de cinco minutos limitada por expiración de sesión y token; DOM con textContent, ninguna persistencia, limpiar al ocultar pestaña, navegar, salir, expirar o recuperar conexión. Al reconectar recargar para verificar permisos. No cubre reinicio, recarga offline, pérdida de WebSocket sin evento offline ni otras páginas operativas. Siguiente paso: prueba de vista local WASM/PWA con autorización offline explícita y arquitectura de claves; no reutilizar cookie opaca ni JWT en almacenamiento del navegador. A5 no está cerrado: ensayos reales en Web/Mobile/Desktop y modelo persistente quedan pendientes. No afirmar soporte offline transversal por este incremento.

## Corte operativo 0025

Recepción, ajuste, reserva, preparación, entrega, devolución y cobro requieren conexión y confirmación de servidor. Cada escritura utiliza operation_id UUID con recibo duradero por tenant, actor y hash del contenido; misma petición devuelve mismo resultado, distinta petición con la misma identidad de operación se rechaza. La UI conserva la solicitud no confirmada en memoria mientras se mantiene la vista/sesión; no simula éxito ni reintenta con un identificador nuevo. No es una outbox persistente, no cubre reinicio, cierre de sesión/navegación a otro componente ni primer acceso sin conexión. A5 y persistencia privada con lease, aislamiento y sincronización permanecen pendientes; no prometer MVP offline completo hasta validarlas en todas las plataformas.

## Corte 0029 — Borrador persistido de pedido
El servidor conserva borradores por tenant y usuario, sin reservas, con versión optimista y recibo idempotente. El cliente autoguarda cada cambio de cliente, cantidad o línea; muestra cambios pendientes cuando no logra guardar, permite reintentar la misma solicitud y advierte al salir. El último guardado se recupera al volver a conectar, incluso tras cambiar de pantalla/dispositivo. Los cambios posteriores no confirmados se mantienen solamente en memoria mientras se conserve el componente. Web Interactive Server no permite editar después de perder el circuito, y MAUI aún no dispone de outbox privada persistente con lease. No se almacena el contenido privado en cookies, localStorage ni service worker. La persistencia offline completa y pruebas por plataforma siguen pendientes.

## Borradores de recepción

Guardado explícito en servidor por usuario y empresa; no modifica existencias. Los cambios sin confirmar permanecen en memoria y se avisa al navegar; no se garantiza persistencia local offline de los datos privados. Reintento de la misma operación para respuesta incierta. Confirmación solo en servidor y en transacción completa. El historial y el detalle requieren conexión autorizada.
