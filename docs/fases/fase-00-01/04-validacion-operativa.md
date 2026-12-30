# Cierre Fase 01 — aceptación del propietario

**Aceptación funcional del propietario (27/12/2026):** confirma que Fundamentos SaaS está completo y correcto hasta el momento en su entorno. Se inicia la planificación de Fase 02 desde `develop` en `2ad47ebcaba30f36412e95e37c8c43d2dc982aa8`. Esta aceptación habilita el avance de desarrollo; no acredita individualmente los controles operativos pendientes ni certifica despliegue en producción. Se conserva el checklist vivo y su evidencia histórica.

[Inicio de Fase 02](../fase-02/00-alcance-y-objetivos.md).

## Antes de cambiar la BD local
1. Para tu PostgreSQL existente, configura ConnectionStrings:clickgest mediante User Secrets
   en API y AppHost. No ejecutar reset ni DB.SQL. Si usas el clúster aislado de ClickGest,
   `scripts/database/postgres-local.ps1 settings` configura los User Secrets sin tocar Git.
2. Detén la aplicación, crea un backup con el cliente nativo PostgreSQL. Configura PGHOST,
   PGPORT, PGUSER y PGPASSFILE/credenciales del usuario en el equipo, sin incluir secretos en Git.
   `pwsh -File scripts/database/postgres-backup.ps1 -Action backup -File C:\backups\clickgest.dump -Database clickgest`
3. Restaura a una base de nombre nuevo `clickgest_restore_fase01`. El comando nunca elimina
   una base existente:
   `pwsh -File scripts/database/postgres-backup.ps1 -Action restore -File C:\backups\clickgest.dump -RestoreDatabase clickgest_restore_fase01`
4. Apunta la conexión de API a esa copia y ejecuta `dotnet run --project ClickGest.API -- --cg-migrate`.
   Repite: debe informar 0 nuevas migraciones. Verifica Security.schema_migrations (0001–0015).
   Si hay discrepancias, detenerse, no resetear la base. Solo aplica luego a tu BD real
   tras validar la copia y confirmar que el backup se puede restaurar.
5. Arranca AppHost. Confirma los resultados con el checklist.

## Matriz de aceptación (no marcar sin evidencia)
| Bloque | Prueba del propietario | Estado |
|---|---|---|
| 1 | Backup y restauración en copia aislada; actualización y reejecución sin pérdida | Pendiente |
| 1 | Confirmar/rotar credenciales históricas y validar User Secrets/SMTP | Pendiente |
| 1 | Verificar SMTP local Mailpit y staging TLS antes de comercializar | Pendiente |
| 2 | Perfil, cambio de contraseña, revocación actual y de otras sesiones | Pendiente |
| 2 | Cuenta A no ve sesiones o empresas de cuenta B; acceso SaaS exclusivo | Pendiente |
| 2 | Trial y Basic no crean segunda empresa; Premium permite hasta 5; reintento no duplica | Pendiente |
| 2 | Cambiar empresa, pulsar F5 y verificar roles, preferencias e invitaciones por tenant | Pendiente |
| 2 | Transferencia de propiedad: contraseña de ambas partes, código SMTP, cancelación, caducidad, aislamiento y revocación de sesiones | Pendiente |
| 2 | Administrador: gestionar equipo y configuración sin transferir propiedad, asignar administradores ni acceder al SaaS | Pendiente |
| 2 | Tras transferir, verificar que el titular conserva su suscripción y el nuevo propietario no recibe acceso a otras empresas | Pendiente |
| 3 | Solicitar cambio, aprobar manualmente, renovación, expiración, suspensión, downgrade | Pendiente |
| 3 | Historial confirmado, alerta de próximo vencimiento, métricas globales | Pendiente |
| 3 | Historiales de suscripción y solicitudes: verificar diseño claro/oscuro, vista estrecha, estados, vencimientos, resolución, estado vacío y desconexión | Pendiente |
| 4 | Desconexión durante apariencia, reconexión y sincronización; API no disponible con Internet | Pendiente |
| 4 | Windows/Android y Apple en sus hosts reales: tema, SecureStorage, conexión, logout | Pendiente |
| 4 | Ejecutar contenedores con configuración de staging y health checks | Pendiente |
| 5 | Verificar CI final y protección de develop desde GitHub Settings → Rules | Pendiente |

Los indicadores de ingresos son teóricos por plan activo, no cobros reales. No se envían
recordatorios automáticos de vencimiento por SMTP en este corte; la alerta es en pantalla.
No existe todavía almacenamiento ni sincronización comercial offline: cada vertical slice
de Fase 2 implementará persistencia, outbox, idempotencia, autorización y conflictos. Las
operaciones sensibles siguen online. La app web no autoriza datos privados sin circuito.
La selección de empresa solicita contraseña; no es una opción de suplantación ni permite
pasar de plataforma a empresa sin membresía. En el caso de titular con suscripción vencida,
la pantalla limitada conserva el acceso a la renovación.
El reinicio del servidor web invalida su registro en memoria: reautenticación deliberada.
No se declara producción ni liberación fiscal. Pruebas MAUI y garantías de restauración
requieren evidencia real, no solo compilación. No usar la ejecución de CI anterior para
marcar el checklist del commit nuevo.

- Mi cuenta: comprobar pestañas, edición, cambio de contraseña, identificación de nuevos accesos y revocación masiva conservando el acceso actual; comprobar que una renovación conserva el dispositivo y que la preferencia visual se sincroniza por plataforma. Los accesos anteriores pueden figurar sin identificar.

- Roles: comprobar nombre visible del perfil heredado Administrador anterior, recuento de membresías por rol (solo con `users.read`, sin contar invitaciones), acceso efectivo concedido/no concedido, acciones protegidas del propietario y separación de perfiles planificados. Editar o guardar el perfil anterior con nombre propio no lo promociona al Administrador estándar. No se requiere migración ni se amplían privilegios.

> Nota posterior (Fase 02, migración 0023): la comprobación histórica del perfil Administrador anterior queda sustituida en versiones actuales por verificar que no aparece y que las membresías afectadas conservan acceso de Consulta sin privilegios de administración. El checklist histórico permanece como evidencia de Fase 01.
