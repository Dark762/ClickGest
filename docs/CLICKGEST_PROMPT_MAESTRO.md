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

**Posicionamiento competitivo en España (objetivo de producto, no prestaciones ya verificadas):**

- **Despliegue inmediato sin consultoría obligatoria:** alta autoservicio, configuración inicial e importación guiada para comenzar en minutos con datos básicos, frente a modelos de implantación vertical tradicionales que pueden exigir proyectos de consultoría, formación y adaptación. Medir el tiempo hasta el primer pedido real en pilotos; no prometer una implantación completa en minutos sin validarla.
- **Precio predecible por tramo empresarial:** suscripción plana mensual/anual por tamaño y capacidades del negocio, con márgenes suficientes para personal operativo (comerciales, mozos de almacén, repartidores). Evitar recargos agresivos por cada usuario; mantener usuarios nominativos, permisos y límites transparentes, nunca cuentas compartidas. Los precios/tramos son hipótesis hasta validar coste de servicio y disponibilidad real (§6).
- **Una operativa integrada, offline-first por etapas:** unificar oficina, almacén, ruta y portal B2B sin exigir herramientas externas para el trabajo diario. El alcance real de cada canal y sus operaciones sin conexión se entrega y verifica por fase (§9.4, §11); no anunciar como existentes módulos futuros.
- **Menos trabajo administrativo:** trazabilidad de lote, albaranes valorados y exportación estructurada para el asesor desde el MVP, sin presentar ClickGest como programa de facturación fiscal ni sustituir al asesor o al sistema de facturación vigente del cliente.

## 2. Decisiones tecnológicas que debes respetar

**No reescribas ClickGest en Angular, Ionic, Capacitor, Electron ni otro framework.** No migres de PostgreSQL a SQL Server ni de Dapper a Entity Framework Core únicamente para imitar el prompt original de MayoristaPro.

| Capa | Tecnología y decisión |
| --- | --- |
| Backend | C#, .NET 11 como referencia actual del repositorio (ADR 0007; SDK fijado en global.json), ASP.NET Core Web API y API REST; verifica versiones y dependencias al comenzar |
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
- `App/App.Web`, `App/App.Web.Client`, `App/App.Shared` y `App/ClickGest.App.Native`, con Blazor/MudBlazor y MAUI Hybrid.
- `ClickGest.Application/Features/Customers/Commands/CreateCustomerCommandHandler.cs`: onboarding de cliente SaaS, tenant, usuario y membresía, con validación y Unit of Work.
- `ClickGest.API/Controllers/RegistrationController.cs`: registro progresivo y sesión limitada; el POST anónimo legado de Customers queda retirado.
- `ClickGest.Domain`: entidades agrupadas por Identity, Tenancy y Audit; módulos comerciales con reglas y objetos de dominio (ADR 0005).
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
- **App.Web / App.Web.Client / ClickGest.App.Native:** hosts de plataforma, autenticación y servicios adaptados al entorno. Los datos de negocio viajan a través de la API propia. `ClickGest.App.Native` es el único host MAUI Blazor Hybrid para Windows, macOS (MacCatalyst), Android e iOS; comparte UI con Web mediante `App.Shared`.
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
- **TenantUser:** una membresía por usuario y empresa, con un rol principal y roles personalizados adicionales opcionales (desde migración 0022). Validar que todos correspondan al mismo tenant; los permisos operativos efectivos son la unión de roles activos y no duplican plazas de suscripción.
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

- Registro progresivo: solo correo y contraseña al inicio; verificación por correo obligatoria antes de crear la cuenta. El login identifica exclusivamente mediante correo y contraseña. Una cuenta verificada sin membresía (salvo operador SaaS provisionado explícitamente) tiene acceso limitado al perfil y la incorporación de negocio o invitación; sin JWT comercial ni rol hasta completar una membresía autorizada. Mantener logout, recuperación de contraseña, revocación y expiración de sesiones.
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

- Un registro válido verifica el correo y crea solo la cuenta; después la configuración del negocio crea cliente SaaS, tenant, rol propietario, membresía y prueba de suscripción en una transacción. Un fallo deliberado revierte el alta de negocio y conserva la cuenta verificada para reintentar. Registro repetido/concurrente no duplica identidades ni empresas. No exigir datos fiscales/personales al inicio. Tipos de documento configurables por país: DNI, NIF, CIF, NIE, TIE, pasaporte y otros. Ver [registro progresivo](guias/registro-progresivo.md).
- Usuarios de empresas A y B no pueden listar, leer, modificar, borrar, exportar ni referenciar datos del otro tenant por manipular IDs, rutas o filtros. Probar también relaciones hijo/padre y rol/tenant, archivos y trabajos en segundo plano cuando existan.
- Usuario sin rol/permisos recibe respuestas coherentes de acceso denegado; una membresía revocada pierde acceso.
- Ningún secreto o hash aparece en logs, auditoría, responses, repositorio o artefactos públicos.
- La solución backend compila, pruebas unitarias e integración con BD aislada pasan (o se declaran bloqueos), migraciones inicializan una BD vacía y actualizan una BD de prueba sin pérdida de datos no prevista.

## 6. Modelo comercial SaaS y administración

Implementar un panel de administración de plataforma con registro y gestión de clientes SaaS, empresas y usuarios, estados de suscripción, activación/suspensión, límites, funcionalidades contratadas, métricas comerciales y soporte auditado.

La prueba existente de 14 días puede conservarse como propuesta inicial. Los planes y precios siguientes son hipótesis comerciales que se deben poder configurar (no valores fijos en handlers, UI ni reglas de autorización). La política objetivo es una tarifa plana por tramo de empresa: revisar las referencias iniciales de usuarios frente al uso real de equipos de almacén, comerciales y reparto, incluyendo capacidad operativa suficiente en cada tramo. No modificar por esta especificación los límites, precios, semillas ni reglas de suscripción que realmente existan en `develop`; cualquier cambio comercial requiere aprobación, pruebas de coste y una migración/configuración explícita. Los planes deben reflejar únicamente funcionalidades efectivamente entregadas.

| Plan propuesto | Mensual inicial | Alcance orientativo |
| --- | --- | --- |
| Starter | 29 EUR | 1 empresa, 1 almacén, referencia inicial hasta 3 usuarios a revisar; núcleo comercial MVP: catálogo, clientes/proveedores, pedidos, inventario con lotes/caducidad y FEFO cuando aplique, albaranes valorados, cobros básicos, exportación para asesorías y dashboard básico |
| Professional | 59 EUR | Referencia inicial hasta 10 usuarios a revisar; núcleo MVP más varios almacenes, portal B2B, tarifas, picking, reparto y gestión operativa/económica avanzada según fase |
| Business | 99 EUR | Varias sedes, permisos e inventario avanzados, rentabilidad, auditoría, portal configurable y exportación avanzada |

Prever suscripciones mensuales/anuales, moneda, vigencia, periodo de gracia, estados, límites y catálogo de funcionalidades (feature entitlements). Aplicar límites en servidor también bajo concurrencia. Evitar eliminar datos automáticamente al bajar de plan; definir política de acceso, lectura y reducción de uso.

Durante el MVP se permite gestionar suscripciones manualmente; automatizar pagos más adelante. No obligar a Stripe, bancos u otros proveedores. Si existen campos Stripe históricos, mantener compatibilidad o migrarlos de forma segura solo con justificación. Los importes de la landing se leen de la configuración pública del SaaS y deben ser coherentes con la moneda EUR para España.

## 7. Alcance funcional objetivo

Desarrollar cada módulo mediante casos de uso completos: dominio y reglas → migración SQL → repositorios/handlers → API/seguridad → UI → pruebas → documentación. Los estados propuestos en esta sección representan el objetivo, no funcionalidades ya existentes.

### 7.1. Catálogo y gestión de productos

- Categorías/subcategorías, marcas, variantes, SKU y códigos de barras.
- Fotografías, nombre, descripción, estado activo/inactivo.
- Unidades de medida y presentaciones (unidad, caja, paquete, kilogramo, palé), conversiones y cantidades decimales cuando el negocio las requiera.
- Coste de compra, precio de venta, impuestos configurables (porcentaje decimal, hasta dos decimales en el catálogo inicial), margen, stock mínimo y proveedor/es.
- Búsqueda, filtros, paginación, gestión masiva, importación CSV y exportación en formatos apropiados.
- **MVP (Fase 2):** identificar si el artículo requiere lote y fecha de caducidad; permitir descuentos de línea explícitos y cantidades decimales en unidades admitidas. El inventario y los documentos conservan esa trazabilidad.
- **Fase 3 — peso variable:** artículos almacenados por caja/unidad y tarificados por kg de peso neto real medido en preparación; mantener cantidad logística y peso neto por separado, precio y unidad de facturación comercial, peso estimado inicial y real auditado. Recalcular y validar el total antes de confirmar el despacho/albarán. Empezar por captura manual del peso; básculas conectadas solo como ampliación opcional.
- **Fase 3 — envases retornables:** controlar entregas, devoluciones, roturas/ajustes y saldo de cajas, barriles o palés prestados por cliente, tipo de envase y almacén. Mantener movimientos separados del stock de mercancía vendida y distinguir préstamo, depósito y venta; no contabilizar depósitos como ventas por defecto.
- **Fase 3 — promociones de distribución:** escalas de descuento por volumen y bonificaciones de mercancía tipo «10+1». Definir vigencia, prioridad, base de cálculo y compatibilidad; las unidades bonificadas consumen stock y quedan identificadas sin cargo, con tratamiento impositivo configurable y validado, no deducido por el precio cero. Las promociones automáticas quedan fuera del mínimo MVP.

**Invariantes:** conversiones positivas y coherentes con una unidad base; SKU opcional y único por tenant cuando se informa; código de barras único en el ámbito definido por tenant cuando se informa; precios, cantidades y redondeos con tipos decimales adecuados, nunca punto flotante binario para dinero. Preservar snapshots de SKU (si existe), presentación, precio, impuesto y coste en transacciones históricas cuando corresponda.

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
- **Fase 2 (MVP obligatorio):** lotes, fecha de caducidad y trazabilidad mínima de recepción → reserva → preparación → entrega/devolución. FEFO (first expired, first out: priorizar el lote con vencimiento más próximo) para productos con caducidad; desempate determinista y excepción autorizada con motivo. Excluir lotes bloqueados/caducados según reglas de aptitud configuradas y validadas; los productos sin caducidad no se fuerzan a tenerla. Escaneo y automatización avanzada de ubicación/picking se amplían en Fase 3.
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
- **Fase 3 — autoventa y cobro en ruta:** desde MAUI, el conductor autorizado crea un pedido rápido y su albarán comercial a partir del stock asignado a su vehículo/ruta, y registra cobros en efectivo, tarjeta o transferencia (registro del medio y referencia, no procesamiento bancario obligatorio). Aplicar precios y permisos del tenant, confirmar centralmente, controlar devoluciones, efectivo inicial, ingresos, entregas de dinero y diferencias.
- Cierre y liquidación de caja por conductor/jornada/ruta, con totales por medio, efectivo esperado frente a contado, diferencias justificadas, revisión del responsable y trazabilidad. Sin cierre definitivo mientras haya operaciones pendientes de sincronización. En desconexión registrar borradores/eventos idempotentes como pendientes; no prometer cobranzas externas confirmadas ni numeración definitiva antes de la aceptación del servidor.

### 7.9. Control económico interno

- Cobros de clientes, pagos a proveedores, anticipos, vencimientos y saldos pendientes.
- Asignación de cobros parciales a documentos comerciales, historial y correcciones compensatorias.
- Costes y márgenes por producto, cliente, pedido, periodo y almacén/sede cuando los datos lo permitan. Documenta método de coste (p. ej. promedio ponderado o coste por lote según necesidades), redondeo e interpretación de margen estimado.
- Flujo de caja orientativo, no contabilidad oficial.
- **Límite estricto del MVP:** no emitir, rotular, promocionar ni exportar como facturas fiscales (incluidas las simplificadas), libros oficiales, registros VeriFactu, declaraciones tributarias o asientos contables ya validados. Los campos históricos de factura/hash no acreditan cumplimiento. El cliente debe seguir emitiendo y conservando las facturas que legalmente correspondan mediante su sistema de facturación o asesoría habilitada; un albarán no sustituye esa obligación. Su etiqueta no basta si el uso efectivo del producto equivale a facturación. Validar la frontera funcional y comercial con asesor fiscal/jurídico antes de comercializar, también para anticipos, cobros y devoluciones.

#### 7.9.1. Albaranes comerciales valorados — Fase 2 (MVP)

Generar albaranes PDF/imprimibles desde la API o desde una representación controlada por el servidor, sin servicio externo obligatorio. Mostrar en pantalla, PDF y exportación: **«Albarán de entrega / Documento comercial no fiscal — No sustituye a la factura»**. Usar serie propia de albaranes (p. ej. ALB), distinta de una futura serie fiscal; no usar QR, leyendas ni identificadores reservados a sistemas fiscales ni simular facturas conformes. El precio y desglose tributario son datos comerciales a revisar por la asesoría.

Contenido mínimo de un documento definitivo:

- Identificador estable, tenant resuelto por servidor, serie/año/número correlativo único por tenant y fecha de emisión y entrega diferenciadas; moneda (EUR inicial), referencia al pedido origen y a la entrega, y estado documental.
- Snapshot de emisor y receptor: NIF/CIF u otro identificador fiscal válido según régimen, razón social/nombre fiscal, dirección fiscal completa, dirección de entrega si difiere; exigir los datos fiscales necesarios antes de confirmar este documento, no en el registro inicial de cuenta. Un TIE, pasaporte u otro documento de identidad no equivale automáticamente a NIF fiscal.
- Líneas: SKU, descripción, lote y caducidad si aplica, cantidad, unidad y conversión, precio unitario sin impuestos, descuento (porcentaje/importe identificado), base de línea, código y tipo impositivo, tipo de recargo de equivalencia cuando corresponda, cuotas calculadas y total de línea.
- Totales desglosados por combinación de régimen/código/tipo de IVA y recargo aplicable: bases imponibles, cuotas IVA, cuotas recargo, descuentos y total del documento. Los tipos (incluidos 21 %, 10 %, 4 %, 0 % como ejemplos) y reglas fiscales se configuran y versionan con vigencia; distinguir tipo cero, exención y no sujeción. No inferir el recargo exclusivamente del IVA ni codificar tipos como un catálogo cerrado.
- Estado de cobro (pendiente, parcial, cobrado, según asignaciones válidas), importe cobrado y saldo pendiente; los cambios de cobro no alteran el contenido comercial confirmado.

Reglas de emisión y consistencia: un albarán confirma cantidades realmente entregadas/despachadas según el flujo documentado; admite varios albaranes parciales por pedido sin duplicar la reserva/consumo ni importes. La numeración se asigna al confirmar en el servidor dentro de una transacción con control de concurrencia e idempotencia; los borradores y operaciones offline pendientes no consumen números definitivos. Conservar snapshots inmutables de datos fiscales/comerciales, líneas, cantidades, precios, impuestos, redondeo, fecha, actor y versión de documento. Reimpresión recupera el mismo snapshot; cancelación/devolución/corrección mediante evento o documento comercial compensatorio referenciado, nunca edición silenciosa, borrado o reutilización del número. No declarar esta pauta como cumplimiento de un SIF fiscal: es preparación arquitectónica. Separar estado documental de estado de cobro. Probar concurrencia, entrega parcial, devolución, reimpresión después de modificar maestros, impuestos mixtos y conciliación contable orientativa.

#### 7.9.2. Exportación estándar para asesorías — Fase 2 (MVP)

Exportación CSV y Excel (`.xlsx`) sin depender de un proveedor externo. Entregar dos vistas: dos CSV con cabeceras estables o un libro XLSX con las mismas dos hojas. La finalidad es entregar información comercial estructurada a asesorías españolas (p. ej. a3, Sage, Contasol) para facilitar su revisión/importación sin volver a teclear datos. No prometer compatibilidad nativa con versiones concretas ni importación fiscal automática hasta validar el mapeo con una asesoría piloto y su software.

| Vista | Granularidad y columnas mínimas |
| --- | --- |
| Cabeceras de operaciones / cobros | Una fila por documento; Tenant (solo el autorizado), ID estable, Serie, Año, Número, Fecha emisión, Fecha entrega, Referencia pedido, NIF/CIF cliente, Razón social, Estado documental, Moneda, Base imponible desglosada por tipo/código (p. ej. 21 %, 10 %, 4 %, 0 %, exento/no sujeto diferenciados), Cuota IVA desglosada y total, Cuota recargo de equivalencia desglosada y total si aplica, Total documento, Estado de cobro, Importe cobrado, Pendiente, Medio de pago. Si hay varios medios, indicar MIXTO y desglosar importes por medio en columnas; no duplicar cabeceras. |
| Líneas de detalle | Una fila por línea; ID/referencia estable del documento (tenant/serie/año/número), ID/orden de línea, Fecha, NIF/CIF cliente, SKU, Descripción, Categoría, Lote/caducidad si aplica, Cantidad, Unidad, Precio unitario sin impuestos, Descuento porcentaje/importe, Base línea, Código/tipo de IVA, Cuota IVA, Tipo/cuota recargo si aplica, Total línea y moneda. |

Contrato de datos versionado y documentado: filtrar por fechas de emisión o entrega (selector explícito), estado documental y/o de cobro; definir instante de corte de cobros, incluir fecha/hora de exportación, versión de formato y zona horaria del tenant. Conciliar bases/cuotas/totales de líneas con cabeceras, y cobros asignados + pendiente con importe neto exigible; tratar devoluciones como documentos/eventos compensatorios referenciados. Los valores agrupados por tipo/código se representan con columnas deterministas por combinación impositiva; documentar el mapeo de tipos adicionales, no perderlos. La vista de cobros es un resumen por documento, no un diario de cobros individuales; si una asesoría precisa movimientos/fechas individuales o formatos de asiento específicos, validar esa necesidad como extensión independiente, sin duplicar documentos ni simular asientos fiscales en el MVP.

CSV con codificación UTF-8, separador, escapado, formato decimal y fechas ISO 8601 documentados y estables; XLSX con columnas numéricas y fechas tipadas, identificadores fiscales/SKU como texto. Prevenir inyección de fórmulas en valores de texto exportados, impedir exportaciones cruzadas entre tenants y aplicar permisos, auditoría, filtros consistentes y límites de volumen. Cada archivo/hoja identifica que contiene datos comerciales no fiscales. Validar un caso real de importación/mapeo con el asesor externo (sin dependencia obligatoria de su programa para operar ClickGest). Definir el generador de PDF/XLSX con biblioteca compatible con el stack y licencia comercial comprobada; no cambiar el stack para hacerlo.

#### 7.9.3. Horizonte normativo España — sistemas de facturación y factura electrónica B2B (Fase 4/5)

**Referencia normativa verificada a 26/12/2026; revisar BOE y AEAT en cada hito y antes de publicar funcionalidad fiscal.** Son obligaciones relacionadas pero distintas; no usar «octubre de 2028» como exención general ni fecha de comercialización de software fiscal.

| Obligación | Calendario oficial de referencia | Consecuencia para ClickGest |
| --- | --- | --- |
| Adaptación de SIF de los usuarios sujetos al RRSIF (RD 1007/2023, modificado por RDL 43/2026) | Antes del 06/10/2028 según AEAT | Diseñar base documental ahora y módulo fiscal dedicado posteriormente; distinguir modalidad VERI*FACTU y modalidad no VERI*FACTU conforme al reglamento. |
| Emisión y recepción de factura electrónica B2B obligatoria (RD 238/2026 y Orden HAC/1028/2026) | 06/10/2027 para empresarios/profesionales con volumen de operaciones del ejercicio natural anterior superior a 8 millones EUR; 06/10/2028 para los restantes obligados | Segmento inicial pyme/autónomo por debajo o igual al umbral; no prometer una solución fiscal a empresas con obligación anterior si no se ha entregado. |
| Comunicación de estados y pagos de factura electrónica B2B | 06/10/2027 para el grupo superior al umbral; 06/10/2028 para las demás personas jurídicas/entidades, 06/10/2029 para las demás personas físicas/entidades en atribución de rentas | Incluir en análisis fiscal posterior; diferenciar estados de facturas de los cobros comerciales del MVP. |
| Productores/comercializadores de SIF sujetos al RRSIF | Plazo específico de adaptación para ofrecer software fiscal, indicado por AEAT como 29/07/2025 (salvedades para contratos plurianuales preexistentes) | No existe plazo hasta 2028 para vender un SIF nuevo no conforme. No comercializar, habilitar ni prometer emisión fiscal hasta revisar y cumplir todas las obligaciones de fabricante/proveedor aplicables. Las plataformas privadas de intercambio B2B también tienen requisitos propios desde 06/10/2027 si se pretende operar como tales. |

Fuentes oficiales:
- [RD 1007/2023, texto consolidado y disposición final cuarta](https://www.boe.es/eli/es/rd/2023/12/05/1007/con) y [RDL 43/2026, disposición final primera](https://www.boe.es/eli/es/rdl/2026/11/24/43), convalidado por [Resolución de 22/12/2026](https://www.boe.es/diario_boe/txt.php?id=BOE-A-2026-27040).
- [AEAT, nota de ampliación del plazo de SIF](https://sede.agenciatributaria.gob.es/Sede/iva/sistemas-informaticos-facturacion-verifactu/nota-informativa-ampliacion-plazo-adaptacion-facturacion.html) y [FAQ de ámbitos de aplicación](https://sede.agenciatributaria.gob.es/Sede/iva/sistemas-informaticos-facturacion-verifactu/preguntas-frecuentes/cuestiones-generales-ambitos-aplicacion.html).
- [RD 238/2026, disposición final cuarta](https://www.boe.es/eli/es/rd/2026/03/25/238/con); [Orden HAC/1028/2026, en vigor desde 06/10/2026](https://www.boe.es/eli/es/o/2026/10/02/hac1028); [AEAT, calendario de factura electrónica B2B](https://sede.agenciatributaria.gob.es/Sede/iva/factura-electronica/calendario-implantacion.html).
- [RD 1619/2012, obligaciones de facturación](https://www.boe.es/eli/es/rd/2012/11/30/1619).

La salida comercial de Fase 2 no queda condicionada a entregar el módulo fiscal propio **siempre que** ClickGest mantenga el alcance estrictamente operativo/no fiscal, el cliente pueda cumplir por su canal de facturación separado y se valide dicho alcance antes de comercializar. Diseñar desde Fase 2 series separadas, desglose por línea, snapshots inmutables, correcciones auditables y relación albarán/pedido/cobro. En Fase 4/5 abordar un módulo fiscal aislado, con revisión de ámbito territorial y régimen (incluidas particularidades cuando correspondan), diseño de registros e integridad, emisión/recepción estructurada B2B, estados, interoperabilidad y pruebas de conformidad. Los documentos comerciales previos no se convierten retrospectivamente en facturas ni acreditan certificación. No introducir integración obligatoria con servicios de terceros en el MVP.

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
| Documentos comerciales (Fase 2) | commercial_documents, commercial_document_lines, commercial_document_tax_totals, commercial_document_series (por tenant/serie/año), referencias a orders/deliveries y documentos compensatorios; snapshots del emisor/receptor y condiciones comerciales |
| Economía interna | receivables, payables, payments, payment_allocations (vinculadas al documento comercial cuando aplique) |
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

Para albaranes y cobros, una operación local pendiente usa identificador temporal estable; el servidor resuelve stock, numeración definitiva, snapshot, idempotencia y autorización. La exportación para asesoría se realiza sobre operaciones confirmadas y datos centrales con corte explícito, no sobre borradores/colas desconectadas. La autoventa y liquidación de caja de Fase 3 comparten este mecanismo; no se declara una caja liquidada con cambios no sincronizados.

### 9.5. Identidad visual y preferencias

Sistema de diseño ClickGest compartido en Blazor/MudBlazor: índigo, azul marino, superficies claras/oscuras, tipografía Inter con fallback local y bordes de 12px. Aplicar los modos claro, oscuro y sistema a todos los módulos. PostgreSQL guarda la preferencia del usuario por empresa y plataforma (web/mobile/desktop); caché local de apariencia y pendientes en IndexedDB, sin cookies ni credenciales. Mantener el tema y las preferencias visuales utilizables sin conectividad. Consultar [diseño y estrategia offline](guias/apariencia-y-offline.md).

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
| 2. MVP comercial | Catálogo, clientes, proveedores, compras/recepciones esenciales, inventario y reservas con lotes/caducidades y FEFO, pedidos, preparación/entrega básicas, albaranes valorados PDF no fiscales, cobros básicos, exportación estándar CSV/XLSX de cabeceras y líneas, dashboard básico e interfaz web responsive | Flujo alta/importación → recepción por lote → pedido/reserva FEFO → entrega/albarán → cobro/exportación conciliable. Aislamiento, stock/series concurrentes, snapshots, entrega parcial, devolución y prueba piloto con asesoría; sin emisión fiscal |
| 3. Operaciones y compradores | Portal B2B, tarifas y promociones de distribución, múltiples almacenes/ubicaciones y picking avanzado, peso variable, envases retornables, reparto, autoventa en ruta y liquidación de caja por conductor, notificaciones internas, experiencia MAUI (móvil/escritorio) y PWA si es viable | Comprador realiza pedido propio; operario pesa/prepara; repartidor entrega, cobra y liquida; saldo retornables, documentos/incidencias y recuperación offline auditados |
| 4. Crecimiento | Control económico ampliado, BI y rentabilidad, multisede, planes completos/suscripciones automáticas opcionales, ampliación de sincronización offline, idiomas y optimización; análisis, diseño y piloto del módulo fiscal separado; OCR asistido de albaranes y facturas de proveedor (priorizar sobre automatización solo si hay valor) | Auditoría de cobros/saldos; conflictos controlados; métricas y acceso por sede; alcance fiscal revisado, diseño verificable y piloto conforme antes de publicar |
| 5. Escalabilidad | Automatización, rendimiento, sectores nuevos e integraciones optativas; completar módulo dedicado de factura electrónica B2B/SIF/VeriFactu si no se ha entregado en Fase 4; ampliar OCR asistido si procede | Evidencia de necesidad, evaluación coste/riesgo; el módulo fiscal exige cumplimiento técnico y jurídico, pruebas y aprobación antes de ofrecerse, respetando los hitos regulatorios sin esperar a completar el resto de esta fase |

**MVP vendible mínimo:** la web debe permitir a una empresa registrarse e ingresar, gestionar catálogo (incluidas unidades esenciales), clientes/proveedores, recepción por lote y caducidad cuando aplique, stock y reservas FEFO, creación/confirmación de pedidos, preparación/despacho/entrega/cierre básicos por personal interno, albaranes comerciales valorados PDF, cobros parciales/básicos, indicadores y exportación para asesorías en CSV/XLSX (cabeceras y líneas conciliables). Lotes/caducidad y FEFO forman parte del mínimo desde Fase 2 y no son opcionales para el segmento de alimentación/bebidas/importación. El portal B2B, picking/reparto especializados, múltiples almacenes completos, peso variable, envases retornables, autoventa y liquidación de ruta quedan en Fase 3; OCR asistido y facturación fiscal son iniciativas posteriores. Diseñar y verificar la capacidad offline y recuperación aplicable al flujo desde su primera entrega. No vender el MVP como sustituto de la facturación ni de una solución fiscal vigente.

**Secuencia de entrega para un único desarrollador:** (1) catálogo/clientes/proveedores e importación; (2) recepción/stock por lote, FEFO y concurrencia; (3) pedidos y entregas; (4) albarán/snapshot/serie y cobros; (5) exportación conciliable, dashboard, permisos, pruebas y piloto con mayorista/asesoría. Cada vertical slice incluye migración, API, UI y pruebas según Definition of Done; evitar diseñar todos los módulos futuros de forma exhaustiva antes del piloto. OCR posterior será asistido (extracción, revisión humana obligatoria, confirmación central), no contabilización automática; comenzar por archivos proporcionados por el usuario y evaluar alternativas locales antes de servicios externos.

**Hito fiscal independiente de la secuencia de fases:** proponer como objetivo interno (no fecha normativa ni compromiso de entrega) revisar alcance y capacidad de proveedor en el primer semestre de 2027, piloto técnico/fiscal durante el primer trimestre de 2028 y una versión conforme para el segmento objetivo antes de julio de 2028, con margen respecto al 06/10/2028. No postergar por esperar el cierre de Fase 4 o 5. Para empresas con volumen superior a 8 millones EUR, el hito B2B anterior de 06/10/2027 exige adelantar la solución conforme o mantener explícitamente su facturación por otro canal. Revisar calendario oficial y obligaciones de productor en cada checkpoint (§7.9.3); bloquear publicación y claims fiscales si no existe conformidad validada. Si la capacidad del único desarrollador no permite cumplir la ventana, recortar OCR/automatización y otras ampliaciones, no recortar seguridad ni cumplimiento. Estas son prioridades objetivo, no cambios en el estado de Fase 0/1.

**Inicio Fase 02:** consultar [alcance y objetivos](fases/fase-02/00-alcance-y-objetivos.md), [backlog](fases/fase-02/01-backlog.md) y criterios asociados. Primer bloque: datos maestros comerciales y catálogo. Estado: planificación; no se han entregado nuevos módulos operativos.

### 11.1. Checklist de cierre de fase 1 (estado vivo)

**Aceptación funcional del propietario (27/12/2026):** confirma que Fundamentos SaaS está completo y correcto hasta el momento en su entorno. Se inicia la planificación de Fase 02 desde `develop` en `2ad47ebcaba30f36412e95e37c8c43d2dc982aa8`. Esta aceptación habilita el avance de desarrollo; no acredita individualmente los controles operativos pendientes ni certifica despliegue en producción. Se conserva el checklist vivo y su evidencia histórica.

Estado de referencia previo al corte de cierre: `develop` en `c6b4382a3ffa431fc19424bee9be1666763eb00b`, CI #103 exitosa. Consultar [matriz operativa del cierre](fases/fase-00-01/04-validacion-operativa.md) y la CI del commit que finalmente se integre. Fase 0/1 avanzada; no se considera cerrada por el mero hecho de tener código ni por la CI de un commit anterior. El MVP comercial de fase 2 todavía no está implementado.

#### Bloque 1 — Integridad y seguridad (prioridad P0)

- [x] Unificar UUID de Customer, Tenant, User y Role entre dominio, persistencia y auditoría del onboarding. TenantRepository y UserRepository insertan explícitamente el ID de la entidad.
- [x] Retirar los eventos de auditoría heredados con identificadores vacíos y el publicador genérico desde los repositorios. Conservar auditoría explícita por caso de uso y en su transacción.
- [x] Evitar serialización íntegra de entidades sensibles: proyecciones explícitas de auditoría, exclusión JSON de PasswordHash y rechazo de Guid.Empty en AuditLog.
- [x] Incorporar migración 0007 de alcance comercial: claves foráneas compuestas por tenant, ámbito de sale_items con backfill desde su venta y rechazo de datos históricos incoherentes sin borrarlos.
- [x] Añadir pruebas de regresión de identificadores y datos sensibles de auditoría, referencias cruzadas comerciales, casos legítimos y reejecución de la migración.
- [x] CI del commit de código `fbd89f4` exitosa ([GitHub Actions #51612684016](https://github.com/Dark762/ClickGest/actions/runs/51612684016)): build API/Blazor/AppHost/Watchdog, publicación, unitarias, integración PostgreSQL, HTTP y escaneo de secretos. Revalidar cualquier cambio posterior.
- [ ] Confirmar con el propietario la rotación de todas las credenciales históricamente expuestas y la actualización de los servicios dependientes. No consultar, copiar, imprimir ni reescribir secretos o historial Git como parte de esta tarea.
- [ ] Validar 0007 sobre copia representativa de una base existente antes del despliegue (backup, revisión de colisiones y ventana de mantenimiento).

El código de este bloque queda entregado para revisión; la aplicación de migraciones a producción y la rotación histórica son acciones operativas independientes. Véase [informe del bloque 1](fases/fase-00-01/02-integridad-seguridad.md).

#### Bloque 2 — Base de datos y migraciones

- [x] Implementar ejecutor explícito Npgsql con tabla de versiones, checksum y transacción por migración; baseline mediante reejecución idempotente sobre copia de base existente. No añade dependencia obligatoria. Verificar CI de la entrega.
- [x] Separar bootstrap de migraciones: --cg-init-db solo en base vacía, --cg-migrate para actualización; prueba de reejecución y rechazo de bootstrap sobre base existente.
- [ ] Probar backup/restore y actualización de copia representativa del entorno del propietario.

#### Bloque 3 — Autenticación y sesiones

- [x] Persistencia web online al refrescar, registro en memoria del servidor y cookie opaca; revocación en API y gestión de sesiones de cuenta. Reinicio del host requiere reautenticación; no almacenar JWT en navegador.
- [ ] Validar SMTP real, recuperación completa y verificación obligatoria según entorno.

#### Bloque 4 — Administración SaaS

- [x] Contexto del operador SaaS independiente del tenant comercial: sesión/JWT sin tenant, autorización en vivo mediante `Security.platform_admins`, revocación y auditoría global; entrada ERP explícita sujeta a membresía y suscripción. Pendiente aplicar migración 0011 y smoke en el entorno local.
- [x] Gestión de suscripción manual, solicitudes y auditoría de estados; control de límites, invitaciones y membresías.
- [x] Cuenta personal, creación de empresas adicionales bajo suscripción con bloqueo por cliente, selector con reautenticación, historial y métricas globales del administrador.
- [ ] Smoke de cambios de empresa, downgrade y concurrencia en entorno del propietario.

#### Bloque 5 — Pruebas y calidad

- [ ] Ampliar rollback de onboarding con fallo deliberado sobre PostgreSQL real.
- [ ] Ampliar pruebas de aislamiento, concurrencia, seguridad y regresión.

#### Bloque 6 — Infraestructura y plataformas

- [ ] Verificar imagen Docker, entornos, web y MAUI Windows/Android; documentar plataformas Apple.
- [ ] Exigir checks de CI en develop según decisión del propietario.

#### Bloque 7 — Documentación y cierre

- [x] Actualizar README, ADR y matriz de validación operativa sin declarar las pruebas locales realizadas.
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


### Propiedad y administración de empresa (Fase 1)
- Un único propietario operativo por empresa. Transferencia independiente del plan: el propietario confirma contraseña, selecciona un miembro activo con correo verificado y envía un código de un solo uso (hash persistido, 24 horas). El destinatario inicia sesión en la misma empresa, confirma código y contraseña; el cambio de ambos roles, auditoría y revocación de sesiones se realiza en una transacción. Cancelación por cualquiera de las partes. No se asigna Owner desde roles o invitaciones.
- Administrador estándar: gestión de roles personalizados, equipo y configuración; no puede crear otros administradores, modificar su acceso ni transferir propiedad. Los roles personalizados solo conceden permisos explícitamente delegables de módulos ya implementados. Los perfiles estándar son protegidos.
- La migración histórica 0014 preservó los administradores de consulta anteriores sin ampliar derechos. Desde 0023 se retira ese perfil transitorio y se reasignan sus miembros a Consulta, sin conceder gestión ni consulta del equipo automáticamente. El propietario puede asignar expresamente permisos adicionales.
- El titular contractual (billing_user_id) conserva acceso a su suscripción independientemente de su rol dentro de una empresa. No se puede revocar su membresía desde la gestión de equipo mientras sea titular; no se transfieren suscripción, empresas adicionales, ni autorización SaaS. Transferencia contractual fuera de alcance.
- Las transferencias y administración sensible requieren conexión; los futuros permisos comerciales se incorporan al implementar su módulo en fase 2.

### Gestión de suscripción del titular (Fase 1)

- Alta y onboarding autoservicio sin códigos de invitación; las invitaciones se aceptan mediante enlace privado por correo. El código de verificación del email de alta es independiente.
- El titular contractual del Customer (no todos los roles Owner ni operadores de plataforma) consulta plan, vencimiento, uso por empresa y solicitudes. Puede solicitar cambio o renovación conservando el plan actual hasta confirmación manual del operador SaaS. El operador registra el vencimiento y el resultado; se notifica por SMTP, sin pasarela de pago ni emisión fiscal.
- La capacidad se valida en servidor, incluyendo las invitaciones pendientes. No se eliminan datos al reducir plan. Un titular con suscripción vencida, no suspendida ni cancelada, solo tiene acceso a facturación/suscripción y funciones de sesión y apariencia; los permisos comerciales permanecen bloqueados. Cambios requieren conexión; no se encolan pagos ni cambios de plan offline.

- La UI del titular distingue el historial de estados de suscripción (línea temporal, plan, estado registrado, fecha y vencimiento) del historial de solicitudes (tipo, plan, precio mensual, estado y resolución). Ninguno certifica cobros reales. No se muestran pagos ficticios, justificantes ni controles de pago inactivos.

### Pagos de suscripción SaaS — integración prevista antes de comercializar

- Priorizar Bizum para empresas a través de una pasarela bancaria/proveedor habilitado; confirmar entidad, condiciones, disponibilidad y documentación técnica antes de contratar. No usar transferencias personales como mecanismo de conciliación automática. Mantener el proveedor desacoplado de la lógica del dominio.
- Separar suscripción (derechos y vigencia), solicitud (cambio/renovación) y orden/transacción de pago (importe, moneda, Customer, solicitud, referencia interna única, referencia externa, estado, fechas y método). El precio de la orden es un snapshot; aprobación administrativa no implica pago. No presentar eventos históricos como cobros.
- El backend genera referencias de pago por orden ligada al Customer autenticado, valida notificaciones firmadas según protocolo del proveedor, importe, moneda, referencia y estado en servidor; deduplica por identificador externo, aplica cambios de plan y auditoría transaccionalmente y admite conciliación manual ante incidencias. No almacenar credenciales bancarias ni inferir la identidad del pagador por su nombre/teléfono. No confirmar pagos solo por retorno del navegador ni aceptar estados aportados por el cliente.
- Titular: historial separado de pagos reales, con referencia, fecha, importe, método, estado y resultado de la operación. Operador SaaS autorizado: panel de pagos y cobros con identificación del Customer asociado, filtros, alertas de pagos confirmados e incidencias, métricas sobre cobros conciliados y acceso restringido. No confundir pagos SaaS con facturación del negocio mayorista.
- Primera entrega: cobros puntuales y conciliación; renovaciones automáticas y reembolsos según disponibilidad del proveedor y consentimiento, como evolución posterior. Notificaciones de pagos reales se implementan con la integración. Sin dependencia bancaria en desarrollo: entorno de pruebas del proveedor, secretos fuera de Git y simulación explícita en tests. Las operaciones de pago requieren conectividad; no se encolan ni se simulan cobros offline.
- Antes de activar pagos en producción, validar obligaciones de facturación propias de ClickGest SaaS por separado del módulo fiscal ERP de sus clientes. Esta integración no se considera implementada ni bloquea el cierre técnico de Fase 1.

### Home comercial (Fase 1)

- La página pública presenta ClickGest como ERP B2B para distribución mayorista, con registro e inicio de sesión, módulos disponibles frente a planificados, sectores, arquitectura multiplataforma, catálogo de planes y preguntas frecuentes.
- Vista comercial conceptual: no se anuncian funcionalidades futuras como implementadas ni se inventan métricas, clientes, testimonios o certificaciones. La facturación fiscal y la operación comercial offline conservan su alcance y fase.
- El endpoint anónimo de solo lectura `GET /api/public/plans` muestra únicamente planes activos, precio mensual y límites comerciales. No devuelve datos de clientes/tenants, condiciones privadas ni accesos de plataforma. Sin conexión no muestra precios no verificados ni almacena respuestas API en la caché offline. La contratación sigue el flujo de registro y solicitud de cambio existente.

### Mi cuenta: perfil, seguridad, sesiones y preferencias (Fase 1)
- Migración 0015: familia lógica de sesión y metadatos declarativos mínimos (canal, SO y navegador), persistentes al renovar el token. No se infieren dispositivos históricos. La revocación de otras sesiones se limita al usuario autenticado y preserva su familia actual; la reutilización de un token rotado sigue siendo señal de seguridad. Las preferencias reutilizan la sincronización de apariencia existente por plataforma; no se almacenan credenciales adicionales.

### Presentación del catálogo de roles (Fase 1)
- Los perfiles estándar son protegidos; los perfiles personalizados solo muestran permisos administrativos delegables en el editor, con los reservados en una sección informativa. Los perfiles operativos planificados no son asignables. Los recuentos se calculan sobre membresías de la empresa por rol y solo se devuelven a usuarios autorizados a consultar el equipo (`users.read`); no cuentan invitaciones ni se exponen datos de otras empresas. Desde 0023 no existe sección de perfiles heredados: solo perfiles estándar y roles personalizados. La consulta de acceso efectivo distingue permisos permitidos, no concedidos y acciones reservadas por perfil.


### Refuerzo de roles durante Fase 02 (migración 0022)
- La gestión de roles personalizados incluye edición, duplicado, archivo y reactivación. Desde 0024 se permite borrado físico exclusivamente en perfiles sin uso previo demostrable, bajo bloqueo y con auditoría. Los roles con historial, o con historial no verificable, solo se archivan. Impedir el archivo si existe una membresía asignada (principal o adicional) o una invitación pendiente no caducada. La migración 0023 retira el perfil transitorio de 0014 y mantiene los personalizados ya renombrados. Reasigna miembros e invitaciones vigentes al perfil Consulta únicamente si no eleva privilegios; revoca sesiones y registra auditoría. Ver el detalle operativo y las restricciones del migrador.
- Mantener un perfil principal por miembro; permitir roles personalizados adicionales activos, únicos y de la misma empresa. Los permisos delegables se acumulan sin duplicar plazas del plan. Propietario y Administrador estándar son exclusivos; no se conceden como roles adicionales ni alteran la transferencia de propiedad, titularidad contractual o autorización SaaS. Una invitación inicial conserva un rol principal; los roles adicionales se asignan posteriormente.
- Recalcular accesos en servidor y revocar sesiones cuando cambien los permisos o asignaciones; registrar auditoría de antes/después. No permitir modificaciones offline de seguridad sin respuesta del servidor.
- Ver [permisos operativos de Fase 02](fases/fase-02/03-permisos-operativos.md), [backlog](fases/fase-02/01-backlog.md) y [migraciones](base-de-datos/migraciones.md). No altera el checklist histórico de Fase 01.

**Ciclo de vida de roles (0024):** edición/duplicación en diálogo, copia sin membresías ni invitaciones, confirmación de archivo/reactivación/borrado y recuentos de uso. La eliminación de perfiles personalizados se valida en servidor mediante una marca permanente de uso e historial conservador; los perfiles estándar permanecen protegidos. Ver [permisos operativos](fases/fase-02/03-permisos-operativos.md).

### Fase 02 — incremento operativo 0025

Se incorpora un primer corte integrado 2.2–2.5: almacén, inventario por lote, recepción y ajustes, reserva FEFO, preparación y entrega parcial, albaranes comerciales no fiscales con serie y snapshots, devolución completa sin cobro, registro de cobros y exportación CSV/XLSX e indicadores reales. Ver el backlog y los criterios de aceptación de Fase 02 para sus límites, verificación y pendientes; no cambia el stack ni el checklist histórico SaaS. El motor offline persistente, devoluciones parciales/reembolsos, piloto y pruebas locales Web/MAUI no se declaran cerrados. No habilita facturación fiscal ni publicación automática.

### Estándar transversal de paginación de grillas

- Todas las grillas Blazor existentes y futuras utilizan `App.Shared/Components/GridPaginator.razor`: 25 filas iniciales, tamaños 10/25/50/100, rango y total, anterior/siguiente, páginas numeradas, elipsis y salto directo en listados largos. Misma apariencia clara/oscura y adaptable en Web y MAUI.
- Paginación de servidor para directorios, catálogo operativo, inventario, operaciones y listados administrativos con crecimiento: filtros antes de paginar, orden estable, total real y límite de 100 filas por petición, respetando permisos y aislamiento tenant. Las solicitudes SaaS pendientes también se paginan.
- Paginación local en conjuntos acotados y catálogos auxiliares ya cargados (presentaciones, catálogo de roles necesario para asignaciones, categorías, vistas de revisión y selección de exportación). Cambiar de página no modifica la selección ni limita las filas que se importan/exportan. El filtro y el tamaño reinician la página; tras una modificación se ajusta la página si deja de existir.
- En modo sin conexión se pagina únicamente el conjunto local autorizado; no se simula el total remoto ni se amplía la cobertura de caché. Los listados estáticos de emergencia sin runtime Blazor conservan su límite de snapshot.
- Criterio de aceptación: navegar directamente a páginas intermedias/finales, cambiar tamaño y buscar a través de todo el conjunto, comprobar estados vacíos, permisos, selección persistente y diseño responsive.

### Ayuda contextual, estados y calendario comercial
- Reutilizar `ContextHelp.razor` en conceptos de negocio no evidentes y estados operativos: icono de información con explicación concisa, accesible mediante ratón, teclado y toque. No repetir texto decorativo ni sustituir validaciones; usar lenguaje consistente con los futuros tutoriales.
- Lotes: existencia física, cantidad reservada y disponibilidad real calculada en PostgreSQL con los mismos filtros de producto, control, bloqueo y vencimiento del inventario. Mostrar estados descriptivos con ayuda (disponible, reservado, próximo a caducar en 30 días, caducado, bloqueado, agotado, control incompleto, producto archivado y no disponible). Priorizar estados restrictivos. Sin alterar la trazabilidad de movimientos ni permitir vender mercancía no elegible.
- Instantes técnicos y de auditoría se conservan como instantes UTC (PostgreSQL timestamptz). Desde 0027, la zona de sesión predeterminada de la base ClickGest es Europe/Madrid para consultas administrativas nuevas; las conexiones técnicas de API, Dapper y migraciones fuerzan UTC. No se reescriben instantes históricos ni se modifica la zona del clúster. Presentación al usuario y calendario comercial de la primera región: Europe/Madrid (España peninsular), con conversión automática CET/CEST mediante `BusinessTime`. Fechas civiles de caducidad no se desplazan. La selección de un último día de vigencia nuevo vence a medianoche local del día siguiente; no reescribir vencimientos históricos. Los PDF comerciales muestran hora española y las exportaciones conservan la columna UTC para integraciones y añaden una columna local con desfase. No depender del huso del servidor ni del dispositivo. Canarias y otras regiones requieren una futura preferencia territorial explícita.
- Verificar ayuda accesible, estados y disponibilidad en lotes, además de cambios de fecha alrededor de medianoche y horario de verano/invierno.

### Ampliación operativa 2.4–2.7
El backlog de Fase 02 y [los límites fiscales de documentos y mostrador](fases/fase-02/06-documentos-fiscales-y-venta-directa.md) detallan la mejora del PDF e imagen por empresa, analítica diaria/mensual/anual, venta directa comercial con cliente identificado o registro anónimo no fiscal VTA con referencia fiscal externa, y alertas internas de inventario mediante BackgroundService .NET alojado en la API y PostgreSQL. Migración 0032: mínimo por producto, horizonte configurable, correo optativo a responsables autorizados y cola diaria persistente. No requiere proceso Worker independiente. Emisión de ticket fiscal, automatización de caja y validación local/piloto requieren alcance específico; una venta registrada no sustituye la obligación de facturar. No cambia el calendario fiscal anterior ni el stack ni el estado de Fase 01.

### Fase 02 — consolidación 2.8–2.10

Registro durable protegido de operaciones pendientes en Web y MAUI, con reintento explícito e idempotente tras autenticación; no equivale a edición offline integral. Migración 0033: documentos compensatorios parciales por lote y reembolso comercial registrado, saldos e informes ajustados. Véase backlog, estrategia offline y criterios de aceptación. Mantener checklist pendiente hasta pruebas de plataforma y piloto; no emitir facturas ni ejecutar pagos externos.

### Organización de Application — ADR 0006

`ClickGest.Application` se organiza por funcionalidad: DTOs, Commands, Queries, Interfaces, Validators y Services únicamente cuando existan archivos reales. Los namespaces históricos y contratos públicos se conservan; no se modifican los puertos transaccionales, el esquema ni la seguridad multi-tenant. Véase [ADR 0006](adr/0006-application-feature-organization.md). Esta reorganización no altera el estado funcional ni la aceptación de Fase 02.
