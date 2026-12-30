# Diseño ClickGest y trabajo sin conexión
## Decisiones de diseño
- Diseño compartido en App.Shared: índigo, azul marino, superficies claras/oscuras, contraste, bordes 12px y selector Claro/Oscuro/Sistema.
- Formularios de autenticación comparten AuthShell; componentes MudBlazor y estilos globales reutilizables. La ilustración es un esquema del producto, no datos reales. Tipografía Inter si está instalada, con alternativa del sistema y sin dependencia de CDN.
- Canal explícito por host: navegador = web (incluye navegador móvil); MAUI en Windows/macOS = desktop; MAUI en Android/iOS = mobile. No depende del tamaño de pantalla.
- PostgreSQL es fuente de verdad: migración 0008, clave (tenant_id, user_id, platform), FK a la membresía. Para el operador SaaS sin empresa, migración 0011 guarda preferencias independientes por (user_id, platform). GET/PUT api/me/appearance/{platform} derivan identidad del JWT validado por el middleware, no del cliente.
- IndexedDB conserva exclusivamente el modo, marca de cambio local y pendiente por ámbito. Nunca se almacenan contraseñas, JWT, refresh tokens ni datos comerciales. Sin cookies para apariencia. Si el almacenamiento está bloqueado, se usa memoria temporal. El modo de invitado por plataforma conserva el último aspecto del dispositivo sin identidad, y es el valor inicial si el usuario aún no tiene preferencia central.
- Después de autenticar: se obtiene preferencia central, o se crea si no existe; cambios locales pendientes se reintentan cada cuatro segundos mientras la UI está activa. El último guardado recibido por el servidor gana si dos dispositivos del mismo canal editan a la vez. No es una política válida para stock o pedidos. Cambios de invitado (incluida la pantalla web de contingencia) no se atribuyen automáticamente a otra identidad que ya tiene preferencia.
- MAUI conserva su almacenamiento seguro de credenciales; una pérdida temporal de red al restaurar la sesión no implica revocación. No se concede autorización offline.
## Alcance sin conexión de este corte
- Web: la cookie de autenticación HttpOnly/Secure solo identifica una sesión en memoria del servidor; no guarda preferencias ni tokens de la API. Una recarga online restaura la sesión vigente. Un reinicio del host requiere autenticarse nuevamente. Blazor Interactive Server necesita conexión al circuito. El service worker almacena solo la pantalla pública de contingencia y sus estilos/script, después de la primera visita online en un contexto seguro. Permite cambiar apariencia desde esa pantalla sin usar cookies. No almacena HTML privado ni APIs. El circuito desconectado no garantiza que la UI interactiva siga disponible.
- MAUI móvil/escritorio: la UI y los estilos se incluyen en el paquete. El selector usa IndexedDB de la WebView (verificar persistencia real por plataforma). Las operaciones con el servidor siguen requiriendo conectividad. No se promete acceso a módulos privados tras reinicio offline.
- Antes de autenticar, registro, login inicial, verificación, recuperación, invitaciones, cambios de permisos y revocación requieren conexión por seguridad; no se deben encolar contraseñas ni simular confirmaciones. Después de pérdida de red se muestra aviso cuando el navegador la detecta; un fallo de la API puede ocurrir aun con Internet.
## Evolución offline-first de todos los canales
El requisito se adelanta como restricción de arquitectura para los módulos que se construyan; no equivale a declarar el ERP entero offline. La web actual necesita un cliente local ejecutable (Blazor WASM/PWA) y definición explícita de autenticación autorizada y segura; preservar la política actual de no entregar refresh tokens al navegador hasta aprobar otra estrategia. MAUI necesita almacén local transaccional, preferentemente SQLite cifrado cuando contenga datos de empresa. No cachear datos confidenciales indiscriminadamente.
1. Inventario de operaciones/datos por módulo y clasificación pública, sensible y crítica. Definir qué consulta/borrador se permite localmente, cuánto dura una autorización offline y qué ocurre tras revocación.
2. Persistencia local por cuenta y empresa con esquema versionado, cifrado según riesgo y purga en logout/cambio de empresa; app shell web versionado sin secretos.
3. Outbox transaccional e inbox por usuario/tenant, IDs de operación, idempotencia central, versión base, control de concurrencia, backoff y estado pendiente/sincronizado/conflicto/rechazado. Verificar identidad y permiso vigentes al sincronizar.
4. Catálogo, borradores de pedidos y picking; posteriormente recepción de mercancías, entregas e incidencias. Consultas muestran antigüedad de datos; no confirmar reservas, movimientos, cobros ni disponibilidad de stock sin validación central. Nunca convertir conflictos financieros/de existencias en último guardado gana.
5. Pruebas: pérdida de red antes/durante/después del envío, reinicio offline, duplicados, revocación, cuentas/empresas distintas, recuperación, orden y conflictos, Android/iOS/Windows/macOS/navegadores. En web el primer acceso sin caché no puede funcionar sin servidor.
## Validación de este corte
- Aplicar 0008 incremental a la base existente (backup; nunca ejecutar DB.SQL contra datos existentes).
- Probar API con autenticación, aislamiento por usuario/tenant, valores inválidos y plataformas diferenciadas.
- Probar login, cambio de plataforma, refresco, modo sistema, desconexión/reconexión, persistencia IndexedDB y cierre de sesión.
- CI compila backend y web; ejecutar smoke tests MAUI por dispositivo y verificar visualmente componentes MudBlazor, contraste y persistencia de WebView. No considerar finalizado el requisito offline hasta pasar pruebas por módulo.

## Corte de consolidación Fase 01
El selector compartido consulta periódicamente un endpoint público no cacheable de conectividad de la API, mostrando «Servidor no accesible» incluso cuando hay Internet pero falla el servicio. No guarda datos comerciales. En web la pantalla fallback sigue siendo pública; MAUI utiliza el host y los estilos empaquetados. La persistencia transaccional de operaciones comerciales se implementa en vertical slices de Fase 2.


## Lenguaje visual de acciones (Fase 2)

Aplicar las clases compartidas de `App.Shared/wwwroot/app.css` y los iconos semánticos de `App.Shared/Components/ActionIcons.cs` tanto en MudBlazor como en HTML nativo. Evitar estilos independientes por módulo para acciones equivalentes.

| Acción | Icono | Variante |
| --- | --- | --- |
| Nuevo, guardar, buscar, confirmar operación habitual | Añadir, guardar, lupa, confirmar | Primaria violeta, rellena |
| Ver, editar, configurar, duplicar, descargar, actualizar | Ojo, lápiz, engranaje, copia, descarga, recarga | Secundaria violeta, contorno |
| Cancelar formulario, volver, cerrar modal | X, flecha atrás, X | Neutra, contorno |
| Eliminar, quitar, revocar, cancelar operación | Papelera, retirada de usuario o cancelar | Peligro rojo, contorno; relleno para confirmación destructiva |
| Registrar cobro o aprobar pago | Cartera, confirmación | Éxito verde |
| Archivar, bloquear, suspender según impacto | Archivo, candado o bloqueo | Advertencia ámbar; rojo en revocación/desactivación destructiva |

La clase base es `cg-action`; combinarla con `cg-action-primary`, `cg-action-secondary`, `cg-action-neutral`, `cg-action-danger`, `cg-action-danger-solid`, `cg-action-success` o `cg-action-warning`. Las acciones de tabla pueden usar `cg-action-compact`; las de solo icono requieren etiqueta accesible y usan `cg-action-icon` con variante semántica. Tamaño estándar 44 px (compacto 36 px en escritorio y 44 px táctil), borde de 10 px, texto sin mayúsculas forzadas, foco visible y estado deshabilitado legible. Conservar icono y texto para no depender solo del color.

Las pestañas, paginadores, menús y selectores conservan su patrón de navegación. La cabecera interna `cg-team-hero` reduce su mínimo a 104 px, crece con texto largo y se adapta a móvil. No afecta al panel promocional de acceso. Verificar contraste, navegación por teclado, dispositivos táctiles y temas claro/oscuro. No hay migración de base de datos para este cambio.
