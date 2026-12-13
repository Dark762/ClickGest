# Fase 1 — revisión de cierre

Base: develop, ada4fef. No se modifica el stack ni se adelanta el MVP de catálogo/inventario.

| Requisito | Implementación | Validación requerida |
| --- | --- | --- |
| Autenticación API/web/MAUI | JWT, selección de tenant, AuthSession, AuthorizeRouteView, SecureStorage MAUI | Login/logout/refresh real, smoke por host; web pierde sesión al recargar |
| RBAC | Catálogo seed, concesión a Owner, políticas y comprobación en consultas; gestión acotada al Owner | Usuario Viewer tiene lectura pero no escritura; plataforma requiere concesión explícita |
| Aislamiento | Membership actual, sesión/tenant/usuario/expiración; consulta/vínculos por tenant y restricciones SQL | PostgreSQL y API A/B; cada futuro módulo debe usar TenantId y pruebas |
| Administración | Usuarios, miembros, roles, invitaciones, revocación, clientes SaaS, activación y suscripción manual | Flujo de invitación de uso único y límite de plan; operador separado |
| Identidad | Códigos de verificación/reset con hash, expiración, revocación de sesiones; SMTP configurable | Probar entrega en entorno real antes de habilitar verificación obligatoria |
| Integración | Nuevos tests con PostgreSQL desechable, migraciones y HTTP API, CI | Revisar ejecución del commit/PR; no declarar pruebas pasadas sin evidencia |
| Presentación pública | Landing de mayoristas sin cifras ni cumplimiento fiscal inventados | Revisión visual web/dispositivo |
| Seguridad | Configuración sin secretos, unicidad normalizada, auditoría sin hash de contraseña | Confirma rotación de credenciales históricas y revisión de logs |

## Matriz de permisos

| Permiso | Uso |
| --- | --- |
| roles.read | Listar roles y consultar uno dentro del tenant |
| roles.manage | Crear rol; además requiere Owner |
| users.read | Consultar miembros e invitaciones del tenant |
| users.manage | Invitar, cancelar, asignar rol o revocar miembro; además requiere Owner |
| tenant.manage | Reservado para configuración de empresa de ampliaciones posteriores |
| platform.admin | Operador provisionado en Security.platform_admins; independiente del rol Owner |

Owner recibe los permisos iniciales y no puede revocarse o degradarse con las operaciones ordinarias.
Los tokens de invitación se devuelven una única vez al Owner autorizado y se entregan por canal privado.
Un usuario existente debe acreditar su contraseña; los miembros de otra empresa no tienen acceso
hasta aceptar una invitación. La aceptación está serializada y limita el número de miembros según plan.
La autorización fina seguirá siendo obligatoria para todos los módulos futuros.

No se declara facturación fiscal, pago automático o gestión comercial fuera de la fase 1.
Pendientes operativos: verificación de SMTP real, pruebas de MAUI en Windows/Android/iOS/macOS,
rotación de credenciales históricas por el propietario, resultados de CI y aprobación del PR.
La versión de servidor requiere SMTP real y validación del flujo de recuperación/identidad antes
de comercializar. El almacenamiento de sesión web se limita al circuito para no exponer tokens al navegador.

CI del primer commit de esta rama (e23f0f2): compilación de API y Blazor, unitarias,
integración PostgreSQL, pruebas HTTP y escaneo de secretos: correctos
([ejecución](https://github.com/Dark762/ClickGest/actions/runs/49140051186)).
La ampliación de cobertura añade pruebas unitarias de autenticación y autorización y
pruebas con base real del código de verificación y recuperación mediante un capturador de
correo de prueba; el SMTP real requiere configuración y prueba del propietario.
