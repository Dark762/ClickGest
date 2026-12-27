# ADR 0002 — Identidad, autenticación y sesión

- **Estado:** Aceptado para dirección; implementación pendiente.
- **Fecha:** 2026-12-13.
- **Contexto:** `User` es una identidad global del SaaS. `TenantUser` relaciona un usuario
  con una empresa y un rol. Hoy no existe login real: `Login.razor` es un esqueleto y la
  API no tiene middleware de autenticación. `IPasswordHasher` usa BCrypt.

## Problema

Definir un mecanismo de autenticación mantenido, seguro y compatible con Blazor Server,
Blazor WebAssembly y MAUI, sin introducir un proveedor externo obligatorio en el MVP.

## Alternativas

1. **JWT Bearer emitido por la propia API + BCrypt** (elegida para la API y clientes
   nativos).
2. Cookies de autenticación de ASP.NET Core para el host web.
3. Proveedor externo OIDC (Auth0, Keycloak, Entra ID).
4. ASP.NET Core Identity completo con su esquema de tablas.

## Decisión

- La API emite y valida **JWT firmados** (emisor, audiencia, expiración corta y clave
  gestionada fuera del repositorio).
- El host web puede usar cookie segura (`HttpOnly`, `Secure`, `SameSite`) o el token
  según el modo de render; se protege con antiforgery cuando corresponda.
- Los clientes MAUI almacenan el token en el almacenamiento seguro de la plataforma.
- Las contraseñas se almacenan con **BCrypt** (work factor 12) mediante
  `IPasswordHasher`; nunca se registran ni se auditan.
- No se adopta ASP.NET Core Identity en este corte para evitar un cambio de esquema
  masivo no justificado. Se reevaluará si aporta valor demostrado.
- El login no revela si un email existe: credenciales inválidas devuelven el mismo 401.
- Se registran intentos fallidos y accesos sin incluir secretos.

## Consecuencias

- Hay que implementar emisión, rotación de clave, revocación y refresh o re-login.
- El tenant **no** se toma del token como única fuente de verdad: el servidor valida la
  membresía vigente en `TenantUser` (ver ADR 0003).
- Blazor Server y WebAssembly requieren estrategias de almacenamiento distintas; se
  documentará por host.
- Aumenta el trabajo de tests funcionales de autenticación y permisos.

## Pruebas y migración

- Tests unitarios de hash/verificación y validación de claims.
- Tests funcionales: login válido, inválido, usuario inactivo, token expirado y
  membresía revocada.
- No hay migración de contraseñas porque aún no existen usuarios productivos; si los
  hubiera, se migrarían con un rehash controlado en el siguiente login.

### Sesiones SaaS (Fase 1, migración 0011)

Un operador con correo verificado y provisionado explícitamente en Security.platform_admins recibe una sesión sin tenant (JWT con session_scope=platform y sin tenant_id ni rol comercial). La API valida en cada petición el estado de la sesión y la autorización del operador; eliminar el administrador revoca sus sesiones SaaS. El modo empresa exige autenticación explícita, membresía, rol y suscripción vigente, incluso para operadores. Un JWT ERP no concede acceso a las rutas de plataforma. No se crean tenants ficticios ni suscripciones para operar el SaaS. La renovación rota el refresh token y conserva el ámbito; la auditoría de sesión SaaS no requiere customer_id.
