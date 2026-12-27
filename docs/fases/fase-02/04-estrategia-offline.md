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
