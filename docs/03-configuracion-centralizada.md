# Configuración centralizada de ClickGest

## Estructura y responsabilidades

`ClickGest.Shared/Configuration/{Global,API,Web,AppHost,Watchdog}/` contiene
`appsettings.json`, `appsettings.Development.json`, `appsettings.Staging.json` y
`appsettings.Production.json`. Los archivos versionados son valores públicos, vacíos
o placeholders; nunca deben contener credenciales reales.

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
cuatro JSON públicos de Global y del servicio; no se usa un comodín para secretos.

## Orden de precedencia (menor a mayor)

1. Global/appsettings.json y Global/appsettings.{Environment}.json
2. Área/appsettings.json y Área/appsettings.{Environment}.json
3. Appsettings tradicionales en la raíz del servicio, si existen (compatibilidad).
4. Área/appsettings.Private.json y Área/appsettings.{Environment}.Private.json.
5. User Secrets (Development), variables de entorno y argumentos de CLI
   conservan su precedencia habitual del host.

Development busca la carpeta central en el checkout; sin código fuente, como al
publicar, se usa Configuration junto al ejecutable. Staging y Production leen la
carpeta Configuration de la publicación. Los privados opcionales se cargan al arrancar;
reinicia el servicio después de cambiar credenciales.

## Desarrollo local

No hay plantillas `appsettings.Private.Example.json`. El esquema de cada servicio
está en su `appsettings.json` habitual y los archivos de entorno sobreescriben solo
los valores necesarios. Para SMTP, edita la sección `Mail` de
`ClickGest.Shared/Configuration/API/appsettings.json` o su override Development.
Ejemplo sin credenciales:

```json
"Mail": {
  "Host": "smtp.example.com",
  "Port": 587,
  "From": "noreply@example.com",
  "Username": "noreply@example.com",
  "Password": ""
}
```

Guarda la contraseña de SMTP en User Secrets de API o en la variable
`Mail__Password` del proceso. Del mismo modo, suministra los secretos PostgreSQL
y JWT mediante User Secrets/variables de entorno, no en archivos versionados.
Los proyectos API y AppHost ya tienen UserSecretsId. Para configurar una clave nueva
sin imprimirla en PowerShell (solo cuando se inicializa o rota intencionadamente):

```powershell
$bytes = New-Object byte[] 32
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
dotnet user-secrets set "Authentication:Jwt:SigningKey" ([Convert]::ToBase64String($bytes)) --project ClickGest.API/ClickGest.API.csproj
```

Para SMTP puedes utilizar el administrador de User Secrets de Visual Studio del
proyecto ClickGest.API, con la clave JSON `Mail:Password`. No es necesario agregar
un archivo al repositorio. La configuración privada previamente creada permanece
compatible; si existe, tiene prioridad sobre los JSON normales. Migra cualquier
clave privada a User Secrets o variables protegidas y elimina solo las entradas
obsoletas de tu archivo local después de comprobar el arranque.

## Hosting sin gestor de secretos

1. Publica únicamente la API/servicio servidor; no publiques el checkout completo.
2. Copia el archivo privado al servidor **después** de publicar, en
   Configuration/API/appsettings.Private.json (o el área correspondiente). Puedes usar
   appsettings.Production.Private.json para distinguir ambientes. Los JSON públicos
   están en la carpeta de salida, no dentro de wwwroot.
3. Restringe el permiso de lectura a la cuenta del servicio y al administrador.
   El servidor HTTP no debe servir esa carpeta. Mantén copias de seguridad cifradas y
   no envíes el archivo por correo/chat.
4. Si tu hosting permite ubicar archivos fuera del directorio de publicación,
   usa la variable `ClickGest__Configuration__PrivateRoot` con una ruta como
   `/etc/clickgest/private` o `D:\\ClickGest\\private`. Coloca los archivos en
   sus subcarpetas de área (API, Web, etc.). De esta manera sobreviven a una nueva
   publicación. Si no puedes configurar esa variable, conserva y repón el archivo
   privado después de cada despliegue, antes de arrancar.
5. El entorno lo selecciona el host, p. ej. ASPNETCORE_ENVIRONMENT=Production;
   sin configuración explícita, ASP.NET Core utiliza Production.

Los archivos privados contienen texto plano: es una alternativa para hostings
limitados, no un almacén de secretos cifrado. Cuando exista un gestor de secretos o
variables protegidas, prefiérelos. No copies credenciales a WebAssembly o MAUI y no
desactives la validación JWT.

Para SMTP, los campos de Mail son Host, Port, From, Username, Password.
SMTP debe estar configurado para el registro progresivo y la recuperación de cuenta. Verifica el envío real. No publiques credenciales.

## Migración

Los archivos anteriores de API, Web, AppHost y Watchdog se trasladaron al área
correspondiente. Si tienes cambios locales en los archivos anteriores, migra los
valores a los archivos centrales públicos o privados según sean sensibles. La
configuración tradicional de raíz sigue aceptándose, pero evita mantener dos
versiones del mismo ajuste. No se modifican las bases de datos ni las credenciales
existentes.
