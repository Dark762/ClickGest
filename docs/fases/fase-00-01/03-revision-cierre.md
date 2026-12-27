# Fase 1 — revisión de cierre

**Aceptación funcional del propietario (27/12/2026):** confirma que Fundamentos SaaS está completo y correcto hasta el momento en su entorno. Se inicia la planificación de Fase 02 desde `develop` en `2ad47ebcaba30f36412e95e37c8c43d2dc982aa8`. Esta aceptación habilita el avance de desarrollo; no acredita individualmente los controles operativos pendientes ni certifica despliegue en producción. Se conserva el checklist vivo y su evidencia histórica.

[Inicio de Fase 02](../fase-02/00-alcance-y-objetivos.md).

Este documento sustituye la fotografía histórica de cierre anterior. La rama de referencia
antes de la entrega de consolidación era develop c6b4382 (CI #103: 43 pruebas verdes).
El checklist vivo oficial sigue en [sección 11.1 del documento maestro](../../CLICKGEST_PROMPT_MAESTRO.md).

- Registro progresivo por email y contraseña, verificación, onboarding sin código de invitación.
- Invitaciones emitidas solo por email, enlace de un uso; control por empresa y capacidad.
- Login con sesión comercial o plataforma según provisión; F5 online restaura sesión web.
  El reinicio del host requiere login, no hay credenciales en el navegador.
- Cuenta personal: perfil, contraseña (revoca sesiones y tokens de recuperación), listado y revocación.
- Mis empresas: creación con límite por cliente, rol Owner y auditoría; acceso a membresías
  mediante reautenticación con la contraseña, sin compartir credenciales entre tenants.
- Solicitud manual, renovación/cambio, capacidad de downgrade, historial de cambios reales,
  aviso de vencimiento en pantalla y métricas globales exclusivas del operador.
- Configuración sin claves versionadas; homologación conservada.
- Migraciones explícitas con journal, checksum, bloqueo y bootstrap protegido.
- Offline: apariencia local y estado del servidor; datos comerciales aún no implementados.
- Docker, copias/restore y pruebas reales: ver matriz operativa.

No se considera cerrado formalmente hasta revisar la CI de la entrega y los resultados de
[las pruebas del propietario](04-validacion-operativa.md). El MVP comercial permanece Fase 2.
