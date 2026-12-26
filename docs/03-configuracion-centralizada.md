# Configuración centralizada de ClickGest

## Estructura y responsabilidades

`ClickGest.Shared/Configuration/{Global,API,Web,AppHost,Watchdog}/` contiene
`appsettings.json`, `appsettings.Development.json`, `appsettings.Staging.json` y
`appsettings.Production.json`. Según la política vigente (opción 1), la conexión de
PostgreSQL y la clave JWT de desarrollo se guardan directamente en los `appsettings.json`
homologados y versionados de `API` y `AppHost`; el resto de áreas no contiene secretos.
`scripts/check-secrets.ps1` excluye del escaneo esos dos `appsettings.json` homologados
y sigue detectando secretos en cualquier otro archivo del repositorio.

- Global: ajustes comunes de servidor, sin secretos.
- API: PostgreSQL, JWT, SMTP, CORS y autenticación.
- Web: URL de API y ajustes del servidor Blazor; no recibe el secreto JWT.
- AppHost: conexión PostgreSQL para Aspire y opciones MAUI de orquestación.
- Watchdog: conexión propia y endpoints a supervisar. Ajusta la URL de health
  checks para staging/producción; los endpoints localhost son de desarrollo.
- App.Mobile y App.Web.Client: no cargan ni publican esta configuración de servidor.

En la solución .NET, `AddSharedSettings("API")` (o el nombre del área correspondiente)
carga los archivos en tiempo de arranque. AppHost usa el mismo cargador mediante su
`ConfigurationManager`. La compilación y publicación copian explícitamente los
cuatro JSON de Global y del servicio; no se usa un comodín para archivos privados.

## Orden de precedencia (menor a mayor)

1. Global/appsettings.json y Global/appsettings.{Environment}.json
2. Área/appsettings.json y Área/appsettings.{Environment}.json
3. Appsettings tradicionales en la raíz del servicio, si existen (compatibilidad).
4. Área/appsettings.Private.json y Área/appsettings.{Environment}.Private.json.
5. User Secrets (Development), variables de entorno y argumentos de CLI
   conservan su precedencia habitual del host.

Development busca la carpeta central en el checkout; sin código fuente, como al
publicar, se usa Configuration junto al ejecutable. Staging y Production leen la
carpeta Configuration de la publicación. Los archivos se cargan al arrancar;
reinicia el servicio después de cambiar credenciales. Los `appsettings.Private.json`
opcionales del cargador permanecen soportados por compatibilidad, pero este flujo no
los utiliza.

## Desarrollo local

No hay plantillas `appsettings.Private.Example.json` ni se usan archivos
`appsettings.Private.json`. El esquema de cada servicio está en su `appsettings.json`
homologado y los archivos de entorno sobreescriben solo los valores necesarios.
`ConnectionStrings:clickgest` y `Authentication:Jwt:SigningKey` se leen desde:

- `ClickGest.Shared/Configuration/AppHost/appsettings.json` (AppHost / Aspire).
- `ClickGest.Shared/Configuration/API/appsettings.json` (API y validación JWT).

Para actualizar ambos valores a la vez con el clúster aislado de desarrollo,
ejecuta `.\scripts\postgres-local.ps1 settings` (alias `secrets`). El script reescribe
`ConnectionStrings:clickgest` en `AppHost` y `API` y genera una clave JWT aleatoria
de 48 bytes en `API` solo si la actual es placeholder o tiene menos de 32 bytes;
no imprime valores. Reinicia AppHost y la API después de ejecutarlo.

Para SMTP, edita la sección `Mail` de `ClickGest.Shared/Configuration/API/appsettings.json`
o su override de entorno, y configura `Mail:Password` ahí mismo o mediante la variable
`Mail__Password` / User Secrets del proyecto API. Ejemplo:

```json
"Mail": {
  "Host": "smtp.example.com",
  "Port": 587,
  "From": "noreply@example.com",
  "Username": "noreply@example.com",
  "Password": ""
}
```

Los User Secrets y las variables de entorno siguen teniendo prioridad sobre los JSON
si se configuran. Para rotar la clave JWT sin imprimirla en PowerShell (solo cuando
se inicializa o rota intencionadamente):

```powershell
$bytes = New-Object byte[] 32
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
dotnet user-secrets set "Authentication:Jwt:SigningKey" ([Convert]::ToBase64String($bytes)) --project ClickGest.API/ClickGest.API.csproj
```

## Hosting sin gestor de secretos

1. Publica únicamente la API/servicio servidor; no publiques el checkout completo.
2. Los `appsettings.json` de `Configuration/{Global,Área}` se copian a la salida de
   publicación (no dentro de wwwroot). Sustituye en el servidor los valores de
   `ConnectionStrings:clickgest` y `Authentication:Jwt:SigningKey` de los JSON
   publicados, o sobreescríbelos con variables de entorno protegidas del host.
3. Restringe el permiso de lectura de la carpeta `Configuration` a la cuenta del
   servicio y al administrador. El servidor HTTP no debe servir esa carpeta.
4. Si tu hosting permite ubicar configuración fuera del directorio de publicación,
   usa la variable `ClickGest__Configuration__PrivateRoot` con una ruta como
   `/etc/clickgest/private` o `D:\\ClickGest\\private` y coloca los archivos en sus
   subcarpetas de área (API, Web, etc.). De esta manera sobreviven a una nueva
   publicación; el cargador detecta esa ruta antes que la carpeta local.
5. El entorno lo selecciona el host, p. ej. ASPNETCORE_ENVIRONMENT=Production;
   sin configuración explícita, ASP.NET Core utiliza Production.

Estos archivos contienen texto plano: no son un almacén cifrado. Cuando exista un
gestor de secretos o variables protegidas, prefiérelos. No copies credenciales a
WebAssembly o MAUI y no desactives la validación JWT.

Para SMTP, los campos de Mail son Host, Port, From, Username, Password.
SMTP debe estar configurado para el registro progresivo y la recuperación de cuenta. Verifica el envío real. No publiques credenciales.

## Migración

Los archivos anteriores de API, Web, AppHost y Watchdog se trasladaron al área
correspondiente. Si tienes cambios locales en los archivos anteriores, migra los
valores a los archivos centrales públicos o privados según sean sensibles. La
configuración tradicional de raíz sigue aceptándose, pero evita mantener dos
versiones del mismo ajuste. No se modifican las bases de datos ni las credenciales
existentes.

## SMTP local con Mailpit

En Development, la API utiliza SMTP por `localhost:1025` (sin autenticación ni TLS).
La bandeja de prueba se abre en `http://localhost:8025/`. El host SMTP no incluye protocolo ni URL.
`Mail:EnableSsl=false` se permite solo en Development; Staging y Production deben utilizar TLS.
Si la API está en un contenedor, configura el nombre del servicio Mailpit o el host alcanzable desde la red del contenedor, no su propio localhost.
