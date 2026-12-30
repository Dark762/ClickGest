# Configuración centralizada de ClickGest

Las carpetas `ClickGest.Shared/Configuration/{Global,API,Web,AppHost,Watchdog}/`
conservan `appsettings.json`, `appsettings.Development.json`, `appsettings.Staging.json`
y `appsettings.Production.json`. No se crean archivos privados de ejemplo.
Los JSON versionados contienen esquema y valores no sensibles; las claves y conexiones
reales se configuran mediante User Secrets de cada proyecto o variables de entorno.
El escáner de CI incluye API y AppHost sin excepciones.

- API: PostgreSQL, JWT, SMTP, CORS y autenticación.
- AppHost: conexión PostgreSQL y opciones de orquestación MAUI.
- Web: URL de API y opciones Blazor, no recibe claves JWT.
- Watchdog: endpoints de salud y ajustes propios.
- Global: únicamente ajustes comunes sin secretos.
- MAUI y WebAssembly no cargan ni publican la configuración privada de servidor.

Precedencia: Global, área, override por entorno, configuración tradicional/privada
compatible, luego User Secrets (Development), entorno y CLI. Los archivos privados
opcionales heredados no son el flujo recomendado ni se publican.

## Desarrollo
Si utilizas el clúster aislado creado por `scripts/database/postgres-local.ps1 init`, ejecuta
`scripts/database/postgres-local.ps1 settings`. Genera una clave JWT aleatoria si no existe un
User Secret válido, configura ambas conexiones sin mostrarlas y no modifica Git.
Para una base ya existente especifica tú la conexión correcta en User Secrets de
ClickGest.API y ClickGest.AppHost; no uses settings del clúster aislado si tu BD es otra.
En Visual Studio: clic derecho sobre cada proyecto servidor → Administrar secretos de usuario.
API debe tener ConnectionStrings:clickgest y Authentication:Jwt:SigningKey; AppHost
solo necesita ConnectionStrings:clickgest. La clave JWT se mantiene únicamente en API.
No incluyas valores reales en capturas o archivos de configuración versionados.

SMTP: Host, Port, From, EnableSsl y PublicWebUrl en los settings de entorno.
Mailpit local: host localhost, puerto SMTP 1025, bandeja web 8025, TLS desactivado solo
en Development, remitente de prueba y URL pública HTTPS de la web. Username y Password
si hacen falta, por User Secrets o Mail__Username/Mail__Password.
Staging/Production: SMTP con TLS y URL HTTPS real, no localhost; claves y conexiones en
entorno protegido. Reinicia los servicios después de modificar la configuración.

## Credenciales históricas
Eliminar valores del árbol actual no limpia el historial. El propietario debe confirmar
si eran credenciales reales, rotarlas en cada servicio y verificar acceso con las nuevas.
No se reescribe el historial ni se rota una base local desde CI.
