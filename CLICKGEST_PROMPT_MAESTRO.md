# ClickGest — Prompt maestro de evolución hacia un SaaS mayorista

> **Instrucción para la IA de desarrollo:** utiliza este documento como especificación de producto, arquitectura, prioridades y reglas de ejecución. Tu tarea es evolucionar el repositorio existente de ClickGest, no generar una aplicación nueva. Lee primero el código y comprueba el estado real antes de modificarlo.

## 1. Contexto y objetivo

Actúa como arquitecto de software senior, desarrollador especialista en C#/.NET, ASP.NET Core, Blazor, .NET MAUI Blazor Hybrid, PostgreSQL, seguridad multi-tenant, ingeniería de datos, DevOps, UX/UI y análisis de negocio B2B.

- **Producto y nombre comercial:** ClickGest.
- **Repositorio:** https://github.com/Dark762/ClickGest
- **Rama de referencia y desarrollo:** `develop`.
- **Contexto histórico:** el commit `ab967ce1b902317af42e01b868204968b303da95` correspondía a la configuración inicial y alineación de fase 0. No presupongas que es el último commit: inspecciona el HEAD actual de `develop`.
- **Objetivo:** adaptar ClickGest a la visión funcional anteriormente denominada MayoristaPro, manteniendo la arquitectura existente y el ecosistema .NET/Blazor/MAUI.
- **Restricción de recursos:** inicialmente lo mantiene un único desarrollador senior. Prioriza simplicidad, mantenibilidad, seguridad y entrega incremental de valor comercial.

ClickGest pasará a ser un SaaS B2B multiempresa y multiplataforma especializado inicialmente en pequeñas y medianas empresas mayoristas, distribuidoras e importadoras. No será un marketplace ni requerirá servicios de terceros para su operación diaria.

El mercado inicial será España. El sistema debe poder evolucionar hacia otros países y sectores sin duplicar reglas de negocio.

### 1.1. Clientes objetivo

- Distribuidores de alimentación, bebidas, productos latinoamericanos, asiáticos y africanos.
- Importadores especializados y distribuidores de productos de limpieza.
- Mayoristas de hostelería y proveedores de pequeños comercios.
- Empresas que actualmente trabajan con Excel, papel, llamadas y WhatsApp.

### 1.2. Propuesta de valor

Digitalizar el ciclo comercial completo: catálogo y tarifas → pedido → reserva de inventario → preparación → reparto → entrega → cobro → rentabilidad.

Reducir errores de pedidos, pérdidas de stock y productos caducados; agilizar el picking; identificar productos rentables; controlar el crédito y los saldos pendientes; fomentar la recompra mediante un portal B2B propio de cada mayorista.

Ofrecer un sistema sencillo de usar, sin comisiones por venta, con importación y exportación de datos, adaptable a cada empresa y accesible desde escritorio, navegador y móvil.

## 2. Decisiones tecnológicas que debes respetar

**No reescribas ClickGest en Angular, Ionic, Capacitor, Electron ni otro framework.** No migres de PostgreSQL a SQL Server ni de Dapper a Entity Framework Core únicamente para imitar el prompt original de MayoristaPro.

| Capa | Tecnología y decisión |
| --- | --- |
| Backend | C#, .NET 10 como referencia actual del repositorio, ASP.NET Core Web API y API REST; verifica versiones y dependencias al comenzar |
| Arquitectura | Monolito modular, Clean Architecture, DDD pragmático, SOLID, DI y vertical slices cuando aporten valor |
| Aplicación | MediatR, commands/queries, FluentValidation, DTOs, autorización de casos de uso y eventos internos |
| Persistencia | PostgreSQL, Npgsql, Dapper, repositorios específicos y Unit of Work; SQL parametrizado y migraciones versionadas |
| Frontend web | Blazor Web App, modos de renderizado Server/WebAssembly según necesidad real, MudBlazor y componentes Razor compartidos |
| Móvil y escritorio | .NET MAUI Blazor Hybrid, MudBlazor, servicios nativos solo donde se requieran; Android, iOS, Windows y macOS según targets y entornos soportados |
| UI reutilizable | `App.Shared` como biblioteca Razor compartida, más componentes, modelos, estados y clientes de API específicos según plataforma |
| PWA | Evaluar e implementar una PWA Blazor cuando el caso de uso lo justifique; no dar por hecho que existe por disponer de WebAssembly. Validar caché, autenticación e instalación |
| Autenticación | Implementación segura compatible con el stack existente. Evaluar ASP.NET Core Identity con almacén compatible con PostgreSQL/Dapper o una alternativa mantenible; no inventar un protocolo de autenticación propio |
| Actualización en tiempo real | SignalR cuando exista una necesidad funcional; evitar suscripciones permanentes innecesarias |
| API y documentación | OpenAPI y Scalar; contratos tipados y errores ProblemDetails |
| Pruebas | xUnit, Moq, FluentAssertions o equivalentes ya utilizados, integración con PostgreSQL real de pruebas y pruebas funcionales de API |
| Infraestructura | Aspire para desarrollo/orquestación local; Docker, despliegue Linux de API/web, PostgreSQL, reverse proxy HTTPS (Nginx/Caddy), CI/CD |
| Observabilidad | OpenTelemetry, Serilog, Seq y health checks/Watchdog, aprovechando lo que ya existe |

La aplicación MAUI será el host nativo para móvil y escritorio; la web seguirá utilizando Blazor. No fuerces Linux de escritorio nativo si los targets MAUI actuales no lo soportan: ofrece acceso web/PWA y documenta la limitación. No prometas una plataforma hasta verificar su compilación y distribución.

Conserva versiones estables y compatibles y verifica el estado de soporte/licencias de dependencias antes de introducir o actualizar paquetes. Cualquier cambio de stack relevante exige una justificación técnica, un ADR y aprobación del propietario del proyecto. No agregues microservicios, Kubernetes, brokers, motores analíticos externos ni integraciones obligatorias en el MVP.

## 3. Estado inicial y revisión obligatoria del repositorio

En la revisión previa se observaron los siguientes componentes (confirma si han cambiado):

- `ClickGest.slnx`; proyectos Domain, Application, Infrastructure, API, Shared, AppHost, ServiceDefaults y Watchdog.
- `App/App.Web`, `App/App.Web.Client`, `App/App.Shared` y `App/App.Mobile`, con Blazor/MudBlazor y MAUI Hybrid.
- `ClickGest.Application/Features/Customer/Commands/CreateCustomerCommandHandler.cs`: onboarding de cliente SaaS, tenant, usuario y membresía, con validación y Unit of Work.
- `ClickGest.API/Controllers/RegistrationController.cs`: registro progresivo y sesión limitada; el POST anónimo legado de Customers queda retirado.
- `ClickGest.Domain/Entities`: Customer, Tenant, User, TenantUser, Role, Permission y AuditLog.
- `ClickGest.Infrastructure/Scripts/Postgres/DB.SQL`: esquema relacional inicial de Management y Security, con tablas SaaS, catálogos, seguridad, ventas, stock y notificaciones.
- `App/App.Shared/Pages/Public/Home.razor`: landing comercial ERP generalista; `Login.razor` y página privada Main inicialmente esqueléticas.
- Proyectos de pruebas unitarias, de integración y funcionales. Confirmar casos realmente escritos, compilados y ejecutados.
- Las tablas products, categories, suppliers, business_clients, sales, sale_items e inventory_logs no implican módulos funcionales terminados.

### 3.1. Primera acción de la IA

Antes de editar:

1. Confirma repositorio, rama, commit, historial y árbol de archivos. Lee `AGENTS.md`, README, documentación y convenciones existentes, incluidos los archivos de instrucciones locales aplicables.
2. Inspecciona solución, proyectos, dependencias, configuración, rutas, APIs, casos de uso, repositorios, tablas, restricciones, fixtures y pruebas. No copies valores sensibles a informes.
3. Identifica qué está completo, parcial, solo modelado, simulado o ausente; no confundas textos de marketing con implementación.
4. Ejecuta las comprobaciones de compilación y pruebas disponibles sin tocar sistemas productivos. Si faltan SDK, workloads MAUI, emuladores, credenciales o PostgreSQL de pruebas, documenta exactamente qué no pudo verificarse.
5. Entrega una matriz de brechas con evidencia por archivo, un backlog priorizado, dependencias entre tareas y criterios de aceptación. Reconcilia este documento con decisiones ya aprobadas en el repo; plantea contradicciones antes de reescribir.
6. Comienza por los cambios críticos de la fase 0/1. Trabaja por vertical slices pequeñas. No implementes las cinco fases en una misma iteración.

## 4. Arquitectura objetivo: evolucionar, no reconstruir

Mantén las capas actuales y organiza funcionalidades por módulos de negocio dentro de ellas. Extrae un proyecto adicional solo si evita acoplamiento real y tiene beneficio demostrado.

- **Domain:** entidades, agregados, value objects, invariantes, interfaces de dominio/persistencia y eventos; sin dependencia de ASP.NET, Blazor, PostgreSQL o Dapper.
- **Application:** casos de uso, commands/queries, DTOs, validación, orquestación, transacciones lógicas, autorización y contratos.
- **Infrastructure:** SQL/Dapper, conexiones, transacciones, persistencia, migraciones, almacenamiento, documentos, envío de notificaciones y procesos programados.
- **API:** REST, autenticación, extracción segura de contexto de tenant, políticas de autorización, middleware, rate limiting, errores y OpenAPI.
- **Shared:** conservar componentes verdaderamente transversales; no convertirlo en un contenedor de dependencias de todas las capas. Separar responsabilidades y eliminar referencias cíclicas o acoplamientos de Domain con MVC o persistencia si los hubiera.
- **App.Shared:** componentes Razor/MudBlazor, modelos de presentación, formularios, clientes tipados y abstracciones de interfaz dependientes de casos de uso, no del acceso directo a datos.
- **App.Web / App.Web.Client / App.Mobile:** hosts de plataforma, autenticación y servicios adaptados al entorno. Los datos de negocio viajan a través de la API propia.
- **AppHost / ServiceDefaults / Watchdog:** conservar y mejorar orquestación, telemetría, diagnóstico y configuración por entorno.

### 4.1. Límites de módulos propuestos

SaaS & Identity; Catálogo; Clientes y Tarifas; Proveedores y Compras; Inventario; Pedidos; Operaciones de Almacén; Entregas; Portal B2B; Control Económico; Informes; Configuración y Auditoría.

Mantén una única API y base de datos inicialmente. Los módulos se comunican mediante casos de uso, contratos y eventos internos; evita acceder indiscriminadamente a tablas ajenas. No dupliques lógica entre hosts web y MAUI. Prioriza consistencia transaccional sobre sofisticación arquitectónica.

Toda decisión significativa se documentará en un ADR: problema, alternativas, decisión, consecuencias, estrategia de pruebas y migración.

## 5. Seguridad, SaaS y multi-tenancy (prioridad crítica)

### 5.1. Modelo conceptual

Respeta y clarifica la semántica del modelo actual:

- **Customer (cliente del SaaS):** titular contractual de una suscripción; puede ser propietario de uno o varios tenants empresariales. No es el cliente comprador del mayorista.
- **Tenant:** empresa operadora, con datos, configuración y límites independientes.
- **User:** identidad de acceso única, interna al SaaS.
- **TenantUser:** membresía y rol del usuario en una empresa. Validar que el rol corresponda al mismo tenant.
- **BusinessClient:** comprador o establecimiento comercial de un tenant. Puede tener cuentas de acceso al portal B2B separadas o vinculadas mediante un diseño autorizado, con alcance restringido al cliente y sus establecimientos.
- **Warehouse / Branch:** almacén o sede de un tenant. Pertenecen a una empresa y nunca se usarán como sustituto de TenantId.

Distingue administración de la plataforma SaaS (global), administración de cada empresa y usuarios compradores del portal. Ninguno hereda privilegios del otro de forma implícita.

### 5.2. Aislamiento de datos

- Base PostgreSQL compartida inicialmente; todo dato de negocio que sea propiedad de una empresa queda inequívocamente asociado a un tenant.
- Resuelve el tenant activo en el servidor desde identidad, membresía y permisos vigentes. Nunca confíes únicamente en un TenantId enviado por formulario, cabecera, ruta o cliente.
- Incluye ámbito de tenant en todas las consultas y escrituras, incluidos búsqueda, conteos, joins, reportes, exportaciones, archivos, jobs y notificaciones. No aceptes repositorios genéricos que omitan ese ámbito.
- Impide referencias cruzadas entre tenants mediante restricciones de integridad adecuadas (por ejemplo, relaciones compuestas con tenant_id donde corresponda), además de las validaciones y políticas de aplicación. Evalúa RLS como defensa adicional, no como único control; documenta cómo se evita la fuga de contexto en conexiones reutilizadas.
- Gestiona acceso por sede/almacén cuando corresponda y aplica mínimo privilegio.
- Separa físicamente o mediante autorizaciones verificadas los archivos de clientes; descarga autorizada, límites de tamaño y validación de tipo/contenido.
- Para operaciones globales de administración, crea permisos, rutas y casos de uso explícitos; registra acciones sensibles.

### 5.3. Autenticación y autorización

- Registro progresivo: solo correo y contraseña al inicio; verificación por correo obligatoria antes de crear la cuenta. El login identifica exclusivamente mediante correo y contraseña. Una cuenta verificada sin membresía tiene acceso limitado al perfil y la incorporación de negocio o invitación; sin JWT comercial ni rol hasta completar una membresía autorizada. Mantener logout, recuperación de contraseña, revocación y expiración de sesiones.
- Diseñar autenticación web y nativa conforme a protocolos/librerías mantenidos, con gestión segura de cookies o tokens según el host, protección CSRF cuando corresponda y almacenamiento seguro en dispositivo. No persistir credenciales/tokens de larga duración en texto plano.
- Completar RBAC, permisos granulares, selección de tenant, administración de membresías e invitaciones con expiración y uso único.
- Crear el rol propietario/administrador inicial explícitamente durante el onboarding y verificar límites de plan.
- Aplicar autorización en API y casos de uso. Ocultar controles en la interfaz no constituye seguridad.
- Usar HTTPS, configuraciones CORS por entorno con orígenes mínimos, limitación de peticiones, protección frente a intentos abusivos y tratamiento de errores sin filtrar detalles internos.
- Auditoría de accesos, cambios de roles, cambios de inventario/pedidos/cobros, exportaciones y operaciones administrativas. Registrar actor, tenant, entidad, acción y tiempo correctamente; nunca contraseñas, hashes de contraseña, tokens ni secretos.

### 5.4. Corregir riesgos identificados en fase inicial

Verifica primero si ya se han resuelto:

- Cadenas de conexión con contraseñas en archivos `appsettings*.json` versionados. Mover secretos a User Secrets en desarrollo y variables de entorno/gestor de secretos en despliegue. Añadir plantillas inocuas y comprobación de secretos en CI; informar al propietario que debe revocar/rotar las credenciales reales expuestas y gestionar su historial Git. No mostrar ni reutilizar los valores, ni reescribir/publicar el historial sin autorización.
- Login y página privada sin funcionalidad real; GET provisional y CRUD incompletos. Implementarlos o retirar rutas no operativas de la exposición pública.
- Alta de membresía sin rol administrador asignado. Corregirla con una transacción verificable.
- Auditoría con identificadores vacíos, serialización íntegra de entidades y guardado mediante otra conexión. Proteger campos sensibles, asignar identificadores válidos de actor/entidad/tenant, modelar eventos de ámbito global explícitamente y garantizar consistencia con la operación de negocio. Evitar eventos publicados antes de confirmar la transacción cuando producen efectos externos. No confundir un intento fallido con un cambio confirmado.
- Verificar que la misma conexión y transacción llegan a cada llamada Dapper de un caso de uso transaccional y que la reversión ocurre una sola vez desde el responsable de la transacción. Garantizar coherencia entre IDs generados por dominio/BD, resultados devueltos y eventos.
- El script DB.SQL contiene recreación destructiva de tablas. Conservar un script bootstrap solo para entornos desechables; introducir migraciones incrementales e idempotentes según proceda, revisión y copias de seguridad. No ejecutar DROP/TRUNCATE ni migraciones destructivas contra datos existentes sin autorización y plan de recuperación.
- Revisar exposición de dev tunnels, observabilidad y documentación de API por entorno; no exponer recursos de desarrollo, paneles o APIs privadas públicamente sin controles.
- Revisar el Dockerfile y las referencias entre proyectos: comprobar que restore/build/publish funcionan con la solución modular.

### 5.5. Criterios de aceptación de fundamentos

- Un registro válido verifica el correo y crea solo la cuenta; después la configuración del negocio crea cliente SaaS, tenant, rol propietario, membresía y prueba de suscripción en una transacción. Un fallo deliberado revierte el alta de negocio y conserva la cuenta verificada para reintentar. Registro repetido/concurrente no duplica identidades ni empresas. No exigir datos fiscales/personales al inicio. Tipos de documento configurables por país: DNI, NIF, CIF, NIE, TIE, pasaporte y otros. Ver docs/05-registro-progresivo.md.
- Usuarios de empresas A y B no pueden listar, leer, modificar, borrar, exportar ni referenciar datos del otro tenant por manipular IDs, rutas o filtros. Probar también relaciones hijo/padre y rol/tenant, archivos y trabajos en segundo plano cuando existan.
- Usuario sin rol/permisos recibe respuestas coherentes de acceso denegado; una membresía revocada pierde acceso.
- Ningún secreto o hash aparece en logs, auditoría, responses, repositorio o artefactos públicos.
- La solución backend compila, pruebas unitarias e integración con BD aislada pasan (o se declaran bloqueos), migraciones inicializan una BD vacía y actualizan una BD de prueba sin pérdida de datos no prevista.

## 6. Modelo comercial SaaS y administración

Implementar un panel de administración de plataforma con registro y gestión de clientes SaaS, empresas y usuarios, estados de suscripción, activación/suspensión, límites, funcionalidades contratadas, métricas comerciales y soporte auditado.

La prueba existente de 14 días puede conservarse como propuesta inicial. Los planes y precios siguientes son hipótesis comerciales que se deben poder configurar (no valores fijos en handlers, UI ni reglas de autorización):

| Plan propuesto | Mensual inicial | Alcance orientativo |
| --- | --- | --- |
| Starter | 29 EUR | 1 empresa, 1 almacén, hasta 3 usuarios, catálogo, clientes, pedidos, inventario y dashboard básico |
| Professional | 59 EUR | Hasta 10 usuarios, varios almacenes, portal B2B, tarifas, lotes/caducidades, preparación, entrega, cobros e informes avanzados |
| Business | 99 EUR | Varias sedes, permisos e inventario avanzados, rentabilidad, auditoría, portal configurable y exportación avanzada |

Prever suscripciones mensuales/anuales, moneda, vigencia, periodo de gracia, estados, límites y catálogo de funcionalidades (feature entitlements). Aplicar límites en servidor también bajo concurrencia. Evitar eliminar datos automáticamente al bajar de plan; definir política de acceso, lectura y reducción de uso.

Durante el MVP se permite gestionar suscripciones manualmente; automatizar pagos más adelante. No obligar a Stripe, bancos u otros proveedores. Si existen campos Stripe históricos, mantener compatibilidad o migrarlos de forma segura solo con justificación. Los importes de la landing se leen de la configuración pública del SaaS y deben ser coherentes con la moneda EUR para España.

## 7. Alcance funcional objetivo

Desarrollar cada módulo mediante casos de uso completos: dominio y reglas → migración SQL → repositorios/handlers → API/seguridad → UI → pruebas → documentación. Los estados propuestos en esta sección representan el objetivo, no funcionalidades ya existentes.

### 7.1. Catálogo y gestión de productos

- Categorías/subcategorías, marcas, variantes, SKU y códigos de barras.
- Fotografías, nombre, descripción, estado activo/inactivo.
- Unidades de medida y presentaciones (unidad, caja, paquete, kilogramo, palé), conversiones y cantidades decimales cuando el negocio las requiera.
- Coste de compra, precio de venta, impuestos configurables, margen, stock mínimo y proveedor/es.
- Búsqueda, filtros, paginación, gestión masiva, importación CSV y exportación en formatos apropiados.

**Invariantes:** conversiones positivas y coherentes con una unidad base; SKU/código de barras único en el ámbito definido por tenant; precios, cantidades y redondeos con tipos decimales adecuados, nunca punto flotante binario para dinero. Preservar snapshots de SKU, presentación, precio, impuesto y coste en transacciones históricas cuando corresponda.

### 7.2. Clientes comerciales y tarifas

- Ficha comercial, identificación fiscal, datos de contacto y observaciones.
- Establecimientos/sucursales y múltiples direcciones de entrega.
- Listas de precios por cliente o grupo, descuentos, vigencias, cantidades mínimas/escalas de precio si aportan valor.
- Condiciones de pago, límite de crédito, pedidos históricos, devoluciones y saldo pendiente derivado de operaciones económicas.
- Precio determinado y validado en servidor por una política documentada (prioridad de tarifa, vigencia, descuento, presentación e impuesto); conservar snapshot comercial de pedido. Nunca aceptar precios manipulados por el portal.

### 7.3. Proveedores y compras

- Fichas de proveedores, catálogos internos y relación producto-proveedor.
- Costes de adquisición y su historial.
- Pedidos de compra, recepción total/parcial, devoluciones y seguimiento de proveedores.
- Registrar entrada de mercancía al inventario con documento de origen, almacén, lote/caducidad cuando aplique, coste y actor.
- La recepción confirmada impacta el stock una sola vez; prevenir recepciones duplicadas y permitir correcciones auditadas.

### 7.4. Inventario

- Almacenes, ubicaciones, existencias por producto/presentación base y lote.
- Entradas, salidas, ajustes, transferencias, devoluciones y recuentos físicos.
- Lotes, fecha de caducidad y trazabilidad interna; FEFO para productos con caducidad cuando proceda.
- Inventario físico, reservado y disponible; estados bloqueado/deteriorado/caducado si corresponde.
- Alertas de reposición y caducidades, historial de movimientos y origen de cada operación.

**Reglas críticas:**
1. El stock se controla en unidad base por tenant/almacén y lote/ubicación cuando sea necesario. La presentación vendida se convierte a unidad base usando la conversión registrada en la operación.
2. Mantener un libro de movimientos auditables y un saldo consistente. Define claramente físico, reservado, bloqueado y disponible (físico - reservado - bloqueado, cuando las categorías sean disjuntas).
3. Las reservas, consumos, transferencias y cambios de stock serán atómicos, idempotentes y seguros bajo concurrencia mediante la estrategia transaccional/locking versionada que se compruebe con pruebas reales; no usar read-then-write inseguro.
4. No permitir confirmar cantidades superiores al stock disponible ni stock negativo salvo una política explícita y aprobada; incluso las operaciones offline pendientes se validan centralmente. Cancelación libera reserva; despacho consume el stock según el momento operativo documentado.
5. Operaciones históricas confirmadas se corrigen mediante reversión/movimiento compensatorio y motivo, no alteración silenciosa del historial.
6. Desacoplar el antiguo campo `products.current_stock` progresivamente: evita dos fuentes de verdad. Diseña transición/backfill verificado y conserva datos históricos.

### 7.5. Pedidos comerciales

El pedido no es una venta fiscal. Mantén el historial de ventas existente, si lo hay, y crea un flujo de pedidos independiente y relacionado.

Estado base obligatorio:

`Borrador → Confirmado → En preparación → Preparado → En reparto → Entregado → Cerrado`

Prever cancelación y entregas/preparaciones parciales sin saltos arbitrarios; documentar tabla de transiciones, permisos, reglas, cantidades y auditoría. Empezar con una máquina de estados explícita; hacer configuración de flujos si existe demanda real, manteniendo invariantes.

- Creación manual por comerciales/administradores; creación desde portal B2B.
- Duplicar y repetir pedidos, pedidos recurrentes en una ampliación.
- Líneas, cantidades/presentaciones, descuentos, observaciones y direcciones.
- Confirmación y reserva de stock, preparación parcial, sustitución autorizada de artículos, faltantes, cancelaciones parciales/totales.
- Despacho, entrega, cierre, documentos comerciales imprimibles e historial de cambios.
- Guardar versiones/snapshots de condiciones comerciales y estado del pedido.
- Proteger creación, confirmación, reserva, transición y devolución con claves de idempotencia y control de concurrencia donde aplique.

**Criterios:** confirmar dos pedidos concurrentes sobre stock insuficiente no puede sobre-reservar; cancelar libera solo la cantidad pendiente; una entrega parcial no se contabiliza como total; reintentar un comando no duplica su efecto.

### 7.6. Portal privado B2B

Cada mayorista dispone de su propio portal privado desde navegador, con identidad/configuración por empresa. No crear un catálogo global ni mezclar empresas.

- Catálogo y precios específicos del comprador, filtros y búsquedas.
- Carrito y creación de pedidos, historial, favoritos y repetición de pedidos.
- Estado de preparación/entrega, documentos comerciales y consulta de pedidos pendientes.
- Acceso adaptado a móvil sin instalar aplicación.
- Aislamiento no solo por tenant sino por BusinessClient y establecimiento autorizado; un comprador no ve otros clientes ni información de costes/márgenes.
- Utilizar Blazor y componentes compartidos, con layout/navegación distintos a la administración. El servidor recalcula totales, valida tarifas y stock; la disponibilidad pública puede ser limitada según política empresarial aprobada.

### 7.7. Operativa de almacén

- Panel diario de pedidos a preparar, listas de picking e instrucciones por ubicación/lote.
- Asignación a operarios, escaneo de código de barras/QR, validación de cantidades, sustituciones y faltantes.
- Preparación y confirmación parcial, incidencias, etiquetas y documentos.
- MAUI: cámara, lectores compatibles y experiencia rápida de operario; abstraer funciones nativas y ofrecer alternativa de entrada manual web.
- Dispositivos con reintentos o desconexión no pueden duplicar movimientos ni confirmar preparaciones inválidas. Verificar permisos y cantidades contra la orden y reservas.

### 7.8. Entregas y reparto

- Planificación manual de repartos, agrupación de pedidos, asignación a conductores y orden configurable.
- Lista de paradas para el repartidor, detalle de pedidos, confirmación con fecha/actor, aceptación del receptor y fotos opcionales autorizadas.
- Entregas parciales, incidencias, devoluciones y reintentos.
- Aplicación MAUI específica para repartidores; no exigir mapas externos, geolocalización, optimización de rutas o plataformas de transporte.
- Al cerrar una entrega, impedir cantidades superiores a lo preparado/despachado según la política de estados. Guardar evidencia y eventos sin duplicados.

### 7.9. Control económico interno

- Cobros de clientes, pagos a proveedores, anticipos, vencimientos y saldos pendientes.
- Asignación de cobros parciales a documentos comerciales, historial y correcciones compensatorias.
- Costes y márgenes por producto, cliente, pedido, periodo y almacén/sede cuando los datos lo permitan. Documenta método de coste (p. ej. promedio ponderado o coste por lote según necesidades), redondeo e interpretación de margen estimado.
- Flujo de caja orientativo, no contabilidad oficial.
- No emitir ni promocionar facturas fiscales conformes a normativa en el MVP. Los documentos comerciales deben identificarse inequívocamente como tales; campos previos de hash o factura de ClickGest no prueban cumplimiento. La facturación fiscal será ampliación posterior independiente, previa verificación jurídica y técnica de normativa aplicable en España.

### 7.10. BI y dashboard

Dashboards nativos de Blazor/MudBlazor con gráficos apropiados, sin dependencia obligatoria de Power BI u otro SaaS BI.

- Ventas/pedidos diarios y mensuales, margen bruto estimado, top productos/clientes, baja rotación.
- Pedidos pendientes, productos próximos a caducar, stock mínimo, rotación de inventario.
- Saldos por cobrar, rendimiento del almacén, evolución comercial.
- Filtros de fecha, tenant, sede/almacén y permisos; definir fórmulas, ámbito, moneda, origen y zona horaria para cada indicador.
- Inicializar dashboard con datos reales o estado vacío; separar demostración claramente. No utilizar cifras ficticias como indicadores reales.

## 8. Diseño de datos y migraciones

Conservar los esquemas Management y Security donde resulten adecuados. Proponer modelo entidad-relación antes de crear nuevas tablas; los nombres siguientes son sugerencias que pueden adaptarse a convenciones reales del repositorio.

| Área | Entidades/tablas candidatas |
| --- | --- |
| Catálogo | products, categories, brands, product_variants, units_of_measure, product_unit_conversions, product_barcodes |
| Clientes y tarifas | business_clients, client_addresses, client_locations, price_lists, price_list_items, client_price_lists |
| Compras | suppliers, supplier_products, purchase_orders, purchase_order_items, goods_receipts, goods_receipt_items |
| Stock | warehouses, warehouse_locations, product_batches, stock_levels, stock_reservations, inventory_movements (reutilizar/evolucionar inventory_logs si encaja), stock_counts, transfers |
| Pedidos | orders, order_items, order_status_history |
| Picking | picking_lists, picking_items, picking_incidents |
| Reparto | delivery_runs, deliveries, delivery_items, delivery_incidents, delivery_evidence |
| Economía interna | receivables, payables, payments, payment_allocations |
| SaaS | subscription_plans, subscriptions o historial equivalente, features, plan_features, invitations, tenant_settings |

- Evita duplicar entidades existentes. Diferencia datos maestros globales de los específicos de tenant.
- Define relaciones, restricciones, índices por tenant y patrones de consulta, unicidad de referencias, estrategia de soft delete y retención. No uses soft delete como sustituto de autorización.
- Usa claves y tipos consistentes (UUID según convenciones; decimal preciso para dinero/cantidades; fechas y timestamps correctamente diferenciados). Almacena instantes en UTC y formatea por zona horaria del tenant.
- Diseña migraciones versionadas compatibles con Dapper/PostgreSQL, con scripts de avance, datos iniciales idempotentes cuando aplique y plan de recuperación. No sobreescribas el esquema productivo con un archivo bootstrap.
- Si existe información de producción, conserva y transforma los datos con mapeo comprobado; los cambios de columna, constraints y backfills requieren validación previa y posterior. No borres ventas ni referencias existentes para simplificar el diseño.
- Las consultas de listado deben estar paginadas/filtradas; las exportaciones grandes deben limitarse o procesarse en segundo plano con alcance de tenant guardado y verificado.

## 9. Experiencia de usuario y adaptación de plataformas

### 9.1. Reorientar la identidad y la landing

Conserva ClickGest y su identidad visual existente, modernizándola si es necesario sin copiar interfaces de competidores.

Reescribe la landing y navegación públicas para hablar a mayoristas y distribuidores: inventario y lotes, pedidos, tarifas B2B, preparación y entregas. Comunica solo funciones disponibles; las futuras deben identificarse como previstas. Retira afirmaciones no verificadas sobre número de empresas usuarias, países, cumplimiento fiscal, Veri*factu/AEAT, métricas y capacidades simuladas.

### 9.2. Web, desktop, mobile

- **Web Blazor:** gestión empresarial completa, panel global SaaS y portal B2B público/privado con experiencias y permisos diferenciados. Responsive y accesible.
- **Desktop MAUI Hybrid:** propietario y administrativos: tablas, filtros, operaciones masivas, impresión, exportaciones, atajos de teclado y pantallas grandes. Integración de impresoras/escáneres mediante servicios de plataforma cuando se verifique compatibilidad.
- **Mobile MAUI Hybrid:** comerciales, personal de almacén, repartidores y propietarios: captura rápida de pedidos, disponibilidad, cámara/escáner, picking, incidencias, confirmaciones y resumen. Diseñar flujos táctiles específicos; no limitarse a encoger el desktop.
- **Compartido:** formularios, validaciones de presentación, design system, contratos API y clientes HTTP tipados. No compartir ciegamente navegación ni componentes que deban ser específicos. Mantener lógica de negocio y seguridad en API/Application/Domain.
- Revisar estrategias Server/WebAssembly/Hybrid de DI, HttpClient, rendermode, autenticación, service discovery, configuración de endpoint y red en dispositivos/emuladores; no asumir que localhost o rutas relativas funcionan en todos los hosts.
- Diseño claro/oscuro, accesibilidad, estados de carga/error/vacío, confirmación de operaciones destructivas, inputs y tablas de lectura eficaz; métricas comprensibles para empresarios no técnicos.

### 9.3. Internacionalización

Español inicial e inglés como segundo idioma; preparar recursos para francés, árabe y portugués. Externalizar textos, formatear fechas/números/monedas/unidades por cultura; contemplar RTL cuando se incorpore árabe.

España es el primer contexto fiscal y geográfico; los países/monedas/impuestos/documentos y configuraciones relevantes deben poder definirse sin recompilar. No asumir que soportar un país en datos maestros equivale a cumplir sus requisitos legales.

### 9.4. Offline-first multiplataforma (requisito transversal desde el desarrollo)

El servidor sigue siendo la fuente de verdad. Web, móvil y escritorio deben tener estrategia explícita de funcionamiento y recuperación sin Internet desde el diseño de cada módulo; no limitarlo a un hito posterior. Definir el cliente web ejecutable localmente (WASM/PWA) y SQLite u otra persistencia transaccional local en MAUI. Clasificar datos sensibles y aislar el almacenamiento por usuario/tenant; borrar o invalidar datos cuando corresponda por logout/revocación/cambio de empresa. Las acciones de identidad, seguridad y confirmaciones que dependen del servidor deben indicar que requieren conexión, nunca simular éxito ni eludir autorización.

Priorizar consulta de catálogo, borradores de pedido, picking pendiente, incidencias y confirmación de entregas. Implementar cola persistente, IDs, idempotencia, versionado, resolución explícita de conflictos, reintentos, estado de sincronización y rechazo central de operaciones inválidas. No indicar confirmación definitiva de operaciones críticas offline hasta que la API las acepte. Entregar la infraestructura de sincronización de forma incremental junto a cada módulo desde el MVP; no dar por terminado un flujo sin pruebas de desconexión, reinicio, recuperación y conflictos en los canales previstos.

### 9.5. Identidad visual y preferencias

Sistema de diseño ClickGest compartido en Blazor/MudBlazor: índigo, azul marino, superficies claras/oscuras, tipografía Inter con fallback local y bordes de 12px. Aplicar los modos claro, oscuro y sistema a todos los módulos. PostgreSQL guarda la preferencia del usuario por empresa y plataforma (web/mobile/desktop); caché local de apariencia y pendientes en IndexedDB, sin cookies ni credenciales. Mantener el tema y las preferencias visuales utilizables sin conectividad. Consultar [diseño y estrategia offline](docs/04-apariencia-y-offline.md).

## 10. Infraestructura y calidad

- Configuración separada para desarrollo, pruebas y producción; archivos de ejemplo sin secretos. Aspire para desarrollo y Docker para API/web; CI reproducible y despliegue Linux con reverse proxy, HTTPS y PostgreSQL.
- Versionar migraciones y validar restore/build/test; automatizar publicación y health checks de dependencias reales. Separar entornos y proteger telemetría/paneles.
- Archivos propios con rutas seguras, autorización, límites de tamaño y retención. Exportación CSV/Excel/PDF y etiquetas según alcance.
- Copias de seguridad programadas de base de datos y documentos; probar restauración en entorno aislado y documentar objetivos de recuperación. Evitar pérdida de datos por despliegue.
- Logs estructurados con correlación y redacción de datos sensibles; métricas técnicas con OpenTelemetry; errores coherentes sin stack traces públicos. Para procesos programados, resolver tenant correctamente y controlar concurrencia/idempotencia.
- Proteger datos personales, definir minimización, retención, exportación y eliminación conforme a requisitos aplicables, previa verificación para la comercialización. No afirmar certificación ni cumplimiento legal automático.
- Pruebas unitarias de invariantes; integración PostgreSQL de transacciones, migraciones, concurrencia, aislamiento y repositorios; funcionales HTTP de autenticación y permisos; pruebas de UI y smoke tests por plataforma. No sustituir pruebas críticas de BD por mocks.
- Usa tests reproducibles y fixtures aislados. Prueba casos negativos, límites y reintentos. No declarar que algo funciona si solo se ha escrito código.

## 11. Roadmap y alcance de entrega

Prioriza en este orden, adaptando las estimaciones al estado verificado del repositorio. Los checkpoints exigen resultados verificables antes de considerar una fase terminada.

| Fase | Entrega | Criterio para avanzar |
| --- | --- | --- |
| 0. Diagnóstico y saneamiento | Auditoría de repo, cambios críticos de configuración, credenciales, claims comerciales, migraciones y compilación de referencia. ADRs de stack, identidad y tenancy | Backlog trazable, riesgos documentados y configuración de desarrollo segura |
| 1. Fundamentos SaaS | Auth, tenant/membresías/roles, permisos, onboarding robusto, auditoría segura, admin SaaS básico y pruebas de aislamiento | Registro/login seguros, transacciones e aislamiento verificados en integración y API |
| 2. MVP comercial | Catálogo, clientes, proveedores, compras/recepciones esenciales, inventario y reservas, pedidos, dashboard básico, CSV, exportaciones e interfaz web responsive | Flujo completo desde alta/importación de producto hasta pedido confirmado, stock verificable y cierre comercial inicial; datos reales; sin acceso cruzado |
| 3. Operaciones y compradores | Portal B2B, tarifas avanzadas, almacenes/lotes/caducidades completos, picking, reparto, notificaciones internas, experiencia MAUI (móvil/escritorio) y PWA si es viable | Comprador realiza pedido propio; operario prepara; repartidor entrega; documentos e incidencias auditados |
| 4. Crecimiento | Control económico ampliado, BI y rentabilidad, multisede, planes completos/suscripciones automáticas opcionales, ampliación de sincronización offline, idiomas y optimización | Auditoría de cobros/saldos; conflictos de sincronización controlados; métricas correctas y acceso por sede |
| 5. Escalabilidad | Automatización, rendimiento, sectores nuevos e integraciones optativas. Facturación fiscal solo como iniciativa separada | Evidencia de necesidad, evaluación de coste/riesgo, cumplimiento verificado cuando aplique |

**MVP vendible mínimo:** la web debe permitir a una empresa registrarse e ingresar, gestionar catálogo (incluidas unidades esenciales), clientes/proveedores, entrada de mercancía, stock, creación/confirmación de pedidos y reservas, preparación/despacho/entrega/cierre básicos operados por personal interno, consulta de indicadores y exportaciones esenciales. La experiencia especializada de picking/reparto, el portal de autoservicio, múltiples almacenes completos, tareas nativas especializadas pueden llegar después; la capacidad offline y recuperación aplicable al flujo debe diseñarse y verificarse desde su primera entrega. Si el segmento piloto requiere caducidad/lotes desde la primera versión (por ejemplo alimentación), promover esos requisitos a fase 2 antes de comercializar en ese segmento.

### 11.1. Checklist de cierre de fase 1 (estado vivo)

Estado de referencia: `develop` en `a9e21ea04c6547d6461eae4a2f5eb81f4b6b6246`, CI #18 exitosa. Fase 0/1 avanzada; no se considera cerrada por el mero hecho de tener código ni por la CI de un commit anterior. El MVP comercial de fase 2 todavía no está implementado.

#### Bloque 1 — Integridad y seguridad (prioridad P0)

- [x] Unificar UUID de Customer, Tenant, User y Role entre dominio, persistencia y auditoría del onboarding. TenantRepository y UserRepository insertan explícitamente el ID de la entidad.
- [x] Retirar los eventos de auditoría heredados con identificadores vacíos y el publicador genérico desde los repositorios. Conservar auditoría explícita por caso de uso y en su transacción.
- [x] Evitar serialización íntegra de entidades sensibles: proyecciones explícitas de auditoría, exclusión JSON de PasswordHash y rechazo de Guid.Empty en AuditLog.
- [x] Incorporar migración 0007 de alcance comercial: claves foráneas compuestas por tenant, ámbito de sale_items con backfill desde su venta y rechazo de datos históricos incoherentes sin borrarlos.
- [x] Añadir pruebas de regresión de identificadores y datos sensibles de auditoría, referencias cruzadas comerciales, casos legítimos y reejecución de la migración.
- [x] CI del commit de código `fbd89f4` exitosa ([GitHub Actions #51612684016](https://github.com/Dark762/ClickGest/actions/runs/51612684016)): build API/Blazor/AppHost/Watchdog, publicación, unitarias, integración PostgreSQL, HTTP y escaneo de secretos. Revalidar cualquier cambio posterior.
- [ ] Confirmar con el propietario la rotación de todas las credenciales históricamente expuestas y la actualización de los servicios dependientes. No consultar, copiar, imprimir ni reescribir secretos o historial Git como parte de esta tarea.
- [ ] Validar 0007 sobre copia representativa de una base existente antes del despliegue (backup, revisión de colisiones y ventana de mantenimiento).

El código de este bloque queda entregado para revisión; la aplicación de migraciones a producción y la rotación histórica son acciones operativas independientes. Véase [informe del bloque 1](docs/04-integridad-seguridad-fase-1.md).

#### Bloque 2 — Base de datos y migraciones

- [ ] Adoptar un ejecutor formal (evaluar DbUp) con tabla de versiones y baseline seguro 0001–0007.
- [ ] Separar bootstrap de migraciones productivas y validar inicialización y actualización sin pérdida.

#### Bloque 3 — Autenticación y sesiones

- [ ] Persistencia web segura, validación de renovación y revocación, protección por entorno.
- [ ] Validar SMTP real, recuperación completa y verificación obligatoria según entorno.

#### Bloque 4 — Administración SaaS

- [ ] Evaluar contexto del operador SaaS independiente del tenant comercial.
- [ ] Validar activación/suspensión, expiración, límites concurrentes, invitaciones y roles.

#### Bloque 5 — Pruebas y calidad

- [ ] Ampliar rollback de onboarding con fallo deliberado sobre PostgreSQL real.
- [ ] Ampliar pruebas de aislamiento, concurrencia, seguridad y regresión.

#### Bloque 6 — Infraestructura y plataformas

- [ ] Verificar imagen Docker, entornos, web y MAUI Windows/Android; documentar plataformas Apple.
- [ ] Exigir checks de CI en develop según decisión del propietario.

#### Bloque 7 — Documentación y cierre

- [ ] Actualizar README y ADR, matriz de requisitos y pruebas.
- [ ] Documentar limitaciones, evidencias de CI y cierre definitivo; integrar en develop tras revisión.

No iniciar módulos de fase 2 sobre relaciones comerciales sin integridad tenant ni declarar fase 1 cerrada mientras permanezcan pendientes críticos. No considerar RLS un sustituto de la autorización en aplicación.

## 12. Artefactos y documentación que debes producir

No generes documentación genérica que contradiga el código. Crea/actualiza archivos en `docs/` o la estructura existente, con referencias a casos de uso, decisiones y estado real.

Antes de iniciar cambios amplios, elaborar de forma proporcional:

1. Visión, propuesta de valor, segmento, alcance del MVP y no objetivos.
2. Matriz de requisitos, actores/roles, historias de usuario, casos de uso y reglas de negocio.
3. Arquitectura actual/objetivo: diagramas C4 (contexto, contenedores y componentes relevantes), dependencias y ADRs.
4. Modelo entidad-relación, diccionario de datos, estrategia de migraciones y multi-tenancy.
5. Contratos API (OpenAPI), autenticación y autorización; matriz de permisos y modelo de amenazas.
6. Prototipos de flujos principales y estrategia multiplataforma Blazor/MAUI y offline.
7. Plan de pruebas, despliegue, configuración segura, backups y recuperación.
8. Roadmap, backlog priorizado, dependencias, criterios de aceptación, estimación de esfuerzo/costes/riesgos sustentada en el estado observado, con supuestos explícitos.

Usa documentación viva y ligera. Actualiza el README con instalación, configuración local sin secretos, migraciones, comandos de build/test y pasos para iniciar Aspire, API, web y MAUI en entornos soportados.

## 13. Protocolo de trabajo de la IA

- Trabaja sobre el código existente de `develop`. Crea una rama de trabajo desde su HEAD si tienes autorización para editar el repo; no sobrescribas cambios locales ajenos ni hagas push/merge a main/develop sin aprobación explícita.
- Inspecciona cada archivo antes de editar; conserva diseño, convenciones, intención, componentes y lógica útil. No renombres todo el proyecto, no recrees la solución ni elimines módulos existentes para facilitar la tarea.
- Antes de cada vertical slice, enuncia el objetivo, alcance, archivos a tocar, impacto en datos y pruebas de aceptación. Si hay ambigüedad que afecta a seguridad, datos, modelo comercial o gran coste, solicita decisión del propietario.
- Implementa de extremo a extremo, sin stubs ni datos mock presentados como terminados. Para endpoints de futuras fases, documenta backlog en vez de exponer respuestas vacías con éxito.
- No hagas refactors globales indiscriminados. No cambies tecnologías, dependencias, naming público, esquemas o contratos de API sin valorar efectos y migración.
- Utiliza SQL parametrizado, validaciones y errores coherentes; aplica reglas de negocio en servidor, no solo UI. Evita N+1, consultas sin límites y filtros en memoria sobre datos que deben resolverse en BD.
- Añade pruebas por cada invariante nueva. Ejecuta sesiones de compilación y prueba relevantes, inspecciona diff y corrige fallos antes de cerrar una tarea. Si no se puede ejecutar una prueba, indica el bloqueo y no la marques como superada.
- No conectes a producción, no borres datos, no compartas secretos, no publiques despliegues ni alteres el historial Git sin autorización explícita. Pide aprobación para migraciones destructivas, cambios de licencias o nuevos servicios externos obligatorios.
- Separa hechos verificados, hipótesis y sugerencias. Conserva un registro de avances y decisiones pendientes; no inventes porcentajes de finalización.

### Definition of Done por funcionalidad

- [ ] Requisito y reglas de negocio identificados; alcance y estados documentados.
- [ ] Modelo y migración compatible revisados; integridad y ámbito tenant garantizados.
- [ ] Casos de uso, API y validaciones implementados; autorización comprobada.
- [ ] Interfaz Blazor/MudBlazor apropiada; UI MAUI y servicios de plataforma si corresponden a la fase.
- [ ] Pruebas positivas, negativas y de concurrencia/idempotencia si aplican; tenant A/B si toca datos empresariales.
- [ ] Build y pruebas realmente ejecutados o bloqueos claramente documentados.
- [ ] Documentación, OpenAPI, configuración y criterios de aceptación actualizados.
- [ ] No secretos, no pérdida no autorizada de datos y no regresiones conocidas.

### Formato de informe al terminar cada iteración

1. Objetivo y estado (completado, parcial o bloqueado).
2. Funcionalidad entregada y decisiones tomadas.
3. Archivos agregados/modificados y motivo.
4. Cambios de modelo, migraciones y compatibilidad; pasos de ejecución/rollback cuando procedan.
5. Pruebas y comandos ejecutados, resultados reales, pruebas no ejecutadas y motivo.
6. Riesgos, decisiones requeridas y siguiente tarea prioritaria.

## 14. Instrucción de inicio

**Ejecuta primero la fase 0/1.** Inspecciona el repositorio actual desde la rama `develop` y presenta el diagnóstico y plan de cambios inicial. Después, realiza las correcciones seguras de mayor prioridad y entrega avances pequeños, verificables; comienza por la seguridad de configuración, la integridad del onboarding y el aislamiento multi-tenant. No adelantes la implementación masiva de módulos antes de contar con fundamentos seguros y probados.

La referencia de éxito no es construir muchas pantallas: es convertir ClickGest, sin cambiar su stack, en una plataforma B2B comercializable que permita a una distribuidora gestionar de forma segura y trazable sus pedidos, existencias, almacén, entregas y cobros.
