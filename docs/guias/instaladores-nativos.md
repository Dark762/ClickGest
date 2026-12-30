# Instaladores nativos de ClickGest

El único proyecto nativo es `App/ClickGest.App.Native/ClickGest.App.Native.csproj`.
Este circuito genera paquetes de **prueba privada**, no versiones de producción:
Windows x64 (MSIX) y Android ARM64 (APK, Android 7.0 o posterior según mínimo del proyecto).
iOS y macOS necesitan su propio proceso en macOS y firma Apple; no se generan en este flujo.

## Descargar

En GitHub, Actions → **Native test installers** → ejecución correcta → Artifacts.
Descargar `ClickGest-Test-Windows-x64` o `ClickGest-Test-Android` y extraer el ZIP.
El flujo corre en PRs de cambios nativos/compartidos y se puede ejecutar manualmente
desde develop. Los artefactos expiran tras 14 días. Comprueba SHA256 y origen de la
ejecución antes de instalar. No se publica nada en tiendas.

La identidad de prueba es `com.clickgest.mobile.qa` y el nombre ClickGest (Pruebas).
No reemplaza la aplicación habitual `com.clickgest.mobile` ni comparte su almacenamiento.
Las claves de firma se generan temporalmente en los runners; no se distribuye ninguna
clave privada. El certificado público de Windows expira a los 90 días. Cada build
tiene una clave diferente: una actualización puede requerir desinstalar **solo la app de
prueba**, lo que borra su sesión, borradores y diario local. Sincronizar y cerrar sesión
antes de ello. Para distribución sostenida, definir firma estable, custodia, versiones
y actualizaciones.

## API local (Windows y Android)

Desde la raíz, con la base de datos de desarrollo configurada y migraciones aplicadas,
ejecutar la API directamente (no hace falta abrir puertos de red ni ejecutar la web):

```powershell
dotnet run --project ClickGest.API/ClickGest.API.csproj --launch-profile http
```

Comprobar `http://localhost:5073/health` en el PC. No confundir con el puerto 7226
de la web. Los instaladores se compilan explícitamente con `ClickGestTestInstaller=true`
y usan `http://127.0.0.1:5073/`; solo utilízalos con datos de pruebas, no con datos de
clientes reales. Android requiere redirección USB ADB (abajo). HTTP remoto permanece
bloqueado en la configuración de Android, salvo el host del emulador 10.0.2.2 para
desarrollo. No se desactiva la verificación TLS.

## Windows x64

1. Extraer el ZIP en una carpeta. Comprobar la huella de `ClickGest-Test.cer` con
   `certificate-thumbprint.txt` y el hash del MSIX frente a `SHA256.txt`.
2. Abrir PowerShell como administrador desde esa carpeta e importar únicamente
   el certificado público de la compilación validada en TrustedPeople (no Trusted Root):
   ```powershell
   Import-Certificate -FilePath .\ClickGest-Test.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
   ```
3. Abrir `ClickGest-Test-win-x64.msix` con Instalador de aplicaciones, o
   `Add-AppxPackage -Path .\ClickGest-Test-win-x64.msix`. Si Windows pide una
   dependencia, instalar las dependencias x64 apropiadas del directorio Dependencies
   del mismo paquete cuando estén presentes. Blazor Hybrid también necesita WebView2.
4. Abrir ClickGest (Pruebas) en Inicio e iniciar sesión con un usuario de tu API de desarrollo.
   La aplicación no instala ni ejecuta la API o PostgreSQL.
5. Tras finalizar pruebas, se puede quitar la app desde Configuración de Windows y
   retirar el certificado de prueba de TrustedPeople (solo su huella exacta).

## Android en un teléfono físico

1. Descargar Android SDK Platform Tools de https://developer.android.com/tools/releases/platform-tools
   o utilizar el ADB de Visual Studio/Android SDK. Abrir una terminal en la carpeta
   que contiene el ejecutable adb (usar `./adb` o `.\adb.exe` si no está en PATH).
2. Activar Opciones de desarrollador y Depuración USB en el teléfono. Conectar por
   USB al ordenador propio y aceptar la autorización de ese equipo.
3. Con la API local ejecutándose, ejecutar:
   ```powershell
   adb devices
   adb reverse tcp:5073 tcp:5073
   adb install ClickGest-Test-Android.apk
   ```
   Usar la ruta completa del APK si no está en la carpeta actual. Si hay varios
   dispositivos, seleccionar el correcto con `adb -s SERIAL`.
4. Abrir ClickGest (Pruebas), iniciar sesión con un usuario de pruebas y validar
   catálogo, pedidos, inventario, albaranes y recuperación de sesión. También se puede
   copiar el APK al teléfono e instalarlo desde Archivos autorizando temporalmente
   esa fuente; la conexión USB con adb reverse sigue siendo necesaria para la API local.
5. Al desconectar el USB, no habrá acceso a la API local. Al reconectar, repetir
   adb reverse; al terminar, `adb reverse --remove tcp:5073` y desactivar Depuración USB.
   No abrir la API de desarrollo a Internet. Para probar fuera del PC se necesitará
   una API desplegada con HTTPS válido y una compilación configurada para ese entorno.

## Alcance de las pruebas

Los jobs comprueban compilación, empaquetado, identidad y firma (APK mediante apksigner;
MSIX presencia de firma). La instalación, ejecución, conexión, permisos multiempresa y
datos offline deben verificarse con dispositivos reales. No se considera completada
la distribución pública ni la automatización de actualización. No hay migración de BD.

## Descarga desde el portal web

La opción **Aplicaciones → Descargar aplicaciones** y el menú de usuario enlazan a
`/settings/downloads` tras iniciar sesión. Android se anuncia como futuro lanzamiento
en Google Play: el APK de pruebas sigue siendo exclusivamente un artefacto privado.
No se incluyen archivos binarios ni certificados en el repositorio.

Para probar Windows desde la web, descarga el artefacto ZIP de una ejecución correcta
del flujo Native test installers y guárdalo, sin extraerlo, como
`ClickGest-Test-Windows-x64.zip` en una carpeta fuera de wwwroot. Con la API local
ejecutándose, configura y arranca la web (PowerShell):

```powershell
$env:NativeDownloads__Windows__DevelopmentDirectory = "C:\ClickGest\Instaladores"
$env:ApiBaseUrl = "http://localhost:5073/"
dotnet run --project App/App.Web/App.Web.csproj --launch-profile https
```

En https://localhost:7226/settings/downloads, inicia sesión y descarga el ZIP.
El endpoint exige una sesión web vigente y no acepta rutas ni URLs del navegador.
El fichero local solo está habilitado en Development; el ZIP mantiene las
advertencias de firma temporal y API local descritas arriba.

Para publicar Windows en un entorno comercial, configurar conjuntamente
`NativeDownloads__Windows__ReleaseUrl` (HTTPS directo a MSIX, MSIXBundle, App Installer o ZIP),
`NativeDownloads__Windows__Version` y `NativeDownloads__Windows__Sha256`
(hash del archivo servido, 64 caracteres hexadecimales). La aplicación no genera
la firma ni aloja ese paquete: el operador publica un instalador firmado en un
origen HTTPS bajo su control. El endpoint autenticado redirige al archivo;
el origen de descarga debe gestionar su propia política de acceso si el binario
no debe ser público. Sin configuración válida se muestra que no hay versión
disponible. No publicar los paquetes QA como versiones comerciales.

## Experiencia de acceso nativa

Windows y Android abren el login directamente (sin landing comercial).
Una sesión recuperable desde SecureStorage se restaura con la API y dirige al
espacio apropiado; una sesión revocada vuelve al login. Selección de empresa,
permisos, recuperación por correo y módulos operativos mantienen su lógica.
No se garantiza acceso offline al iniciar sin una sesión restaurable.

Registro, verificación, onboarding, aceptación de invitaciones, restablecimiento
mediante enlace de correo y gestión de suscripción se completan en el navegador.
Los enlaces nativos solo utilizan un origen HTTPS configurado, sin transferir
tokens, credenciales ni sesión: se inicia sesión por separado en la web.
La restricción es de navegación, no sustituye la autorización de la API.
Configurar `ClickGestWebBaseUrl` en la compilación nativa, por ejemplo
`-p:ClickGestWebBaseUrl=https://portal.example.com/`, usando el dominio real
de despliegue. Windows QA/Debug usa https://localhost:7226/ por defecto;
Android QA no presupone que el localhost de la web sea accesible.
La publicación comercial requerirá también configurar el endpoint HTTPS de
la API, firma estable y distribución real. No se ha publicado una versión comercial.

## Versiones, actualizaciones y compatibilidad

Migración nueva: `0034_client_releases.sql`. Aplicar antes de desplegar API/Web.
Desde el panel SaaS, **Versiones y actualizaciones** (`/admin/platform/releases`),
seleccionar plataforma y canal (producción / pruebas), consultar historial y registrar
una versión numérica creciente `MAJOR.MINOR.PATCH`, versión mínima y notas. La
publicación de metadatos NO compila, firma, publica ni sube automáticamente un binario;
primero verificar que el archivo o despliegue real está disponible. Las cuentas
empresa no pueden publicar ni consultar el historial o las estadísticas.
Las observaciones autenticadas cuentan la última versión declarada por cuenta/canal/
plataforma durante 30 días (no dispositivos, ni telemetría exacta); solo se conservan
los últimos datos por cuenta y objetivo. Las filas se eliminan al borrar la cuenta;
si se requiere retención física menor, programar limpieza administrativa.

La API responde a la comprobación de versión desde clientes autenticados al entrar
al espacio operativo y, al navegar, como máximo cada cinco minutos (o manualmente).
La versión mínima `0.0.0` significa opcional. Pruebas y web siempre opcionales.
La obligatoriedad en producción está **desactivada por defecto** hasta verificar la
distribución; habilitar `ClientReleases__EnforceMinimum=true` en la API únicamente
cuando el paquete esté disponible para todos. Para desbloquear una publicación
equivocada, desactivar esa variable y reiniciar la API. El cliente no bloquea al
operador SaaS, configuración personal ni cambio de empresa. Si existe un diario
pendiente en la empresa activa (o no puede leerse), permite recuperación antes de
actualizar. Si la comprobación falla, no presume incompatibilidad. No es una política
de seguridad de API: clientes antiguos no implementan el aviso, y debe mantenerse
compatibilidad de contratos durante el despliegue. No se ofrece sincronización
offline integral ni se borran datos locales.

### Windows: App Installer

Usar una firma estable y un Publisher definitivo (el manifest de pruebas usa
`CN=ClickGest Test`; ajustar la identidad del manifest de producción antes de
firmar con ese certificado, conservarla en versiones siguientes). Compilar sin
`ClickGestTestInstaller` con `-p:ClickGestReleaseVersion=1.1.0` y un número de
compilación creciente `-p:ClickGestBuildNumber=2`. Configurar el origen web HTTPS
`-p:ClickGestWebBaseUrl=https://portal.example.com/` y API HTTPS
`-p:ClickGestApiBaseUrl=https://api.example.com/` (dominios ilustrativos).
No distribuir la compilación con una API de localhost.

Después de firmar y verificar el MSIX x64 de producción, ejecutar en Windows con
SignTool del Windows SDK (o pasar su ruta con -SignTool):

```powershell
.\scripts\native\release\new-windows-appinstaller.ps1 -Package .\ClickGest.msix -PackageUrl https://downloads.example.com/ClickGest-1.1.0.msix -InstallerUrl https://downloads.example.com/ClickGest.appinstaller -Output .\ClickGest.appinstaller
```

El script inspecciona el MSIX, exige firma válida e identidad no QA, y genera el
descriptor App Installer 2021 con comprobación al abrir (cada 4 h) y tarea en
segundo plano. No fuerza el reinicio desde Windows; ClickGest avisa de versión
mínima desde la API. Publicar primero el MSIX versionado y después el descriptor
en la URL estable HTTPS, con el tipo MIME apropiado. Configurar la descarga web
`NativeDownloads__Windows__ReleaseUrl` apuntando al .appinstaller, su versión y
`Sha256` del descriptor. El descriptor dirige a paquetes firmados: el sistema
operativo verifica integridad y firma. Mantener el dominio accesible sin cookies
para App Installer; los paquetes no contienen datos de usuarios ni secretos.
Una instalación inicial mediante .appinstaller queda asociada al canal de
actualizaciones del sistema. Los ZIP QA no se transforman en versiones comerciales.

### Android

Generar el AAB de producción usando la misma identidad `com.clickgest.mobile`,
versión semántica y código de versión creciente, y la firma de subida de Play.
Publicar con Play Console y habilitar actualizaciones automáticas según el
dispositivo. La app enlaza a su ficha oficial de Play; no instala APKs desde
servidores ni integra todavía Play Core In-App Updates. No activar obligatoriedad
hasta que la versión esté accesible a todos los dispositivos compatibles. El APK
QA sigue separado. Configurar API y portal HTTPS igual que Windows.

### Aceptación

Verificar instalación y actualización real de dos versiones consecutivas con la
misma firma/identidad, persistencia de sesión, diario de operaciones, borradores,
reconexión, reversión de la política mínima y despliegue con API compatible.
La firma comercial, alojamiento de los artefactos, entrega de Play y pruebas físicas
no se consideran completados por CI. No borrar ni reinstalar una aplicación real
para actualizarla.

El workflow QA admite inputs `version` y `build_number` al ejecutarlo manualmente; conserva la firma temporal y no publica automáticamente en el catálogo SaaS.

## Generación local reproducible (sin GitHub)

Requisitos: PowerShell 7, .NET 11 SDK y workloads MAUI 11 (instalados con el SDK seleccionado por global.json). Windows x64 requiere Windows SDK,
WebView2 y Visual Studio / herramientas de compilación; Android necesita Java 21,
Android SDK con build-tools y las licencias aceptadas. Instalar según plataforma:

```powershell
dotnet workload install maui-windows
dotnet workload install maui-android
dotnet build App/ClickGest.App.Native/ClickGest.App.Native.csproj -t:InstallAndroidDependencies -f net11.0-android -p:ClickGestNativeTarget=net11.0-android -p:AcceptAndroidSDKLicenses=true
```

Definir ANDROID_HOME y JAVA_HOME con las rutas del SDK instalado. Desde la raíz:

```powershell
./scripts/native/build/publish-desktop.ps1 -Version 1.2.0 -BuildNumber 3
./scripts/native/build/publish-mobile.ps1 -Version 1.2.0 -BuildNumber 3
# Alternativa a los dos comandos anteriores, en Windows:
./scripts/native/build/publish-all.ps1 -Version 1.2.0 -BuildNumber 3
```

Por defecto es Test (identidad QA y API local). Cada ejecución produce archivos
en artifacts/Test/1.2.0-3/desktop o mobile con release.json y SHA256SUMS.txt.
Los scripts rechazan sobreescritura. Puedes proporcionar -OutputDirectory a cada
script individual. Por defecto QA genera claves temporales; para pruebas de
actualización usar el mismo certificado QA mediante -CertificateThumbprint y
el mismo keystore QA mediante -KeyStore, -KeyAlias y archivos de contraseña
externos. No reutilizar claves de producción en pruebas. Los runners siguen
creando firmas desechables. No versionar certificados privados, contraseñas ni
binarios. No hay publicación automática ni cambios en la BD.


### Referencia de parámetros de los scripts de compilación

Desde `scripts/native/build`, PowerShell ofrece la ayuda integrada de cada script sin ejecutar la compilación:

```powershell
Get-Help .\publish-all.ps1 -Full
Get-Help .\publish-desktop.ps1 -Examples
Get-Help .\publish-mobile.ps1 -Parameter KeyStore
```

Los scripts `desktop` y `all` requieren Windows; `mobile` también puede ejecutarse en Linux con las herramientas Android. Los parámetros no se intercambian entre scripts: `publish-all.ps1` transmite los comunes y los de cada plataforma, pero **no admite `-OutputDirectory`**.

| Parámetro | Scripts (`publish-*.ps1`) | Obligatorio | Valor por defecto | Finalidad y restricciones |
| --- | --- | --- | --- | --- |
| `-Version` | all, desktop, mobile | Sí | `—` | Versión comercial MAJOR.MINOR.PATCH, tres enteros de 0 a 65535 sin ceros iniciales (excepto 0); no admite 0.0.0 ni sufijos como beta. |
| `-BuildNumber` | all, desktop, mobile | No | `1` | Número de compilación entero de 1 a 65535. Incrementarlo en cada entrega para evitar regresiones de actualización. |
| `-Environment` | all, desktop, mobile | No | `Test` | Test genera paquetes de QA para API local; Production genera MSIX y/o AAB para distribución comercial. No publica automáticamente. |
| `-OutputDirectory` | desktop, mobile | No | `artifacts/<Environment>/<Version>-<BuildNumber>/<desktop o mobile>` | Ruta de salida nueva (relativa a la carpeta actual o absoluta). Se rechaza cualquier ruta existente, aunque esté vacía. |
| `-ApiUrl` | all, desktop, mobile | Solo Production | `—` | URL HTTPS absoluta de la API, no loopback; sin credenciales, consulta, fragmento, espacios, coma ni punto y coma. En Test debe omitirse. |
| `-WebUrl` | all, desktop, mobile | Solo Production | `—` | URL HTTPS absoluta del portal web con las mismas restricciones que ApiUrl. En Test debe omitirse. |
| `-DownloadBaseUrl` | all, desktop | Solo Production (Windows) | `—` | URL base HTTPS de descarga de Windows, con las mismas restricciones que ApiUrl. Se usa para las referencias del .appinstaller; no sube archivos. En Test no se usa. |
| `-CertificateThumbprint` | all, desktop | Solo Production (Windows) | `Certificado QA nuevo en Test` | Huella hexadecimal de 40 caracteres de un certificado en Cert:\CurrentUser\My con clave privada vigente. El Subject debe coincidir con Publisher del manifest. En Test debe ser CN=ClickGest Test; en Production no puede ser esa identidad. |
| `-SignTool` | all, desktop | No | `signtool.exe` | Nombre en PATH o ruta completa de SignTool del Windows SDK. En Production verifica el MSIX y participa en la generación del descriptor; en Test no se usa. |
| `-TimestampServer` | all, desktop | No | `http://timestamp.digicert.com` | Servidor de sellado de tiempo para la firma MSIX de Production. En Test no se usa. |
| `-KeyStore` | all, mobile | Production; opcional en Test | `Keystore temporal en Test` | Ruta del almacén de claves Android. Si se aporta, también se requieren KeyAlias, KeyPasswordFile y StorePasswordFile. Mantener fuera del repositorio y no incluir comas ni punto y coma en la ruta. |
| `-KeyAlias` | all, mobile | Si se usa KeyStore | `clickgest-test (clave temporal QA)` | Alias de la clave de firma dentro del keystore. Usar el mismo alias y clave al probar una actualización; no reutilizar la clave de producción para QA. |
| `-KeyPasswordFile` | all, mobile | Si se usa KeyStore | `—` | Ruta al fichero local que contiene la contraseña de la clave (no la contraseña literal). Fuera del repo, sin comas ni punto y coma; acceso restringido. |
| `-StorePasswordFile` | all, mobile | Si se usa KeyStore | `—` | Ruta al fichero local que contiene la contraseña del almacén (no la contraseña literal). Fuera del repo, sin comas ni punto y coma; acceso restringido. |
| `-AndroidSdk` | all, mobile | No, si está configurado | `$env:ANDROID_HOME; fallback ANDROID_SDK_ROOT` | Ruta del SDK Android instalado, con build-tools. Si no se aporta ni se resuelve por variables de entorno, falla. |
| `-JavaSdk` | all, mobile | No, si está configurado | `$env:JAVA_HOME` | Ruta del JDK instalado (Java 21 según la guía). Debe contener keytool y jarsigner. Si no se aporta ni existe JAVA_HOME, falla. |

#### Ejecución desde la propia carpeta (QA local)

```powershell
Set-Location 'D:\proyectos\ClickGest\scripts\native\build'
# Windows y Android, en orden:
.\publish-all.ps1 -Version '1.2.1' -BuildNumber 4
# Alternativas individuales (no repetir si la salida ya existe):
.\publish-desktop.ps1 -Version '1.2.2' -BuildNumber 5
.\publish-mobile.ps1 -Version '1.2.2' -BuildNumber 5
```

La versión visible es `1.2.1` y el número de compilación es `4`; Windows forma la identidad de versión del paquete con los cuatro componentes y Android usa el número como versionCode. Incrementar ambos de forma coherente con la última entrega. El script valida los rangos, no consulta el historial de versiones. `publish-all.ps1` puede dejar la salida Windows creada si Android falla: no repetir el conjunto sobre la misma salida existente; ejecutar solo la plataforma pendiente tras revisar la salida parcial o utilizar una nueva versión/build.

Rutas de salida por defecto (desde la raíz del repo):

- Windows: `artifacts/Test/1.2.1-4/desktop/ClickGest-Test-win-x64.msix`.
- Android: `artifacts/Test/1.2.1-4/mobile/ClickGest-Test-Android.apk`.
- Producción: `artifacts/Production/<versión>-<build>/desktop/` o `mobile/`, con MSIX versionado y `.appinstaller` o AAB versionado respectivamente.

Si falla la detección del SDK de .NET, ejecutar desde la raíz `dotnet --version` (debe indicar 11.0.x), `dotnet --list-sdks` y `dotnet workload list`. Si Android no encuentra sus herramientas, comprobar `$env:ANDROID_HOME` y `$env:JAVA_HOME` o pasar `-AndroidSdk` y `-JavaSdk`. No introducir contraseñas en la línea de comandos ni en la documentación; los ejemplos de firma comercial usan rutas de archivos protegidos. Para ensayar actualizaciones QA sin perder datos, conservar una clave de prueba estable independiente de producción (véase la sección anterior y la prueba de actualización al final de esta guía).

Producción Windows: configurar el Publisher definitivo en el manifest del
checkout de publicación (no cambiar el manifest QA del repositorio), instalar el
certificado de firma confiable con clave privada en CurrentUser/My, disponer de
SignTool del Windows SDK y fijar los dominios reales. Usar sellado de tiempo
confiable en el proceso de firma comercial antes de distribuir; comprobar si el
proveedor de firma requiere integración adicional. Ejemplo (dominios ilustrativos):

```powershell
./scripts/native/build/publish-desktop.ps1 -Environment Production -Version 1.2.0 -BuildNumber 3 -ApiUrl https://api.example.com/ -WebUrl https://portal.example.com/ -DownloadBaseUrl https://downloads.example.com/windows -CertificateThumbprint YOUR_THUMBPRINT -SignTool "C:\ruta\signtool.exe"
```

Producción Android: AAB firmado con la clave de subida de Play (no APK de QA).
Guardar el keystore y los dos archivos de contraseña fuera del repo, con permisos
solo para el operador; MSBuild recibe referencias a archivos, no valores literales.
No guardar logs de diagnóstico con secretos. Subir el AAB desde Play Console:

```powershell
./scripts/native/build/publish-mobile.ps1 -Environment Production -Version 1.2.0 -BuildNumber 3 -ApiUrl https://api.example.com/ -WebUrl https://portal.example.com/ -KeyStore "D:\firmas\clickgest.jks" -KeyAlias clickgest -KeyPasswordFile "D:\firmas\key-pass.txt" -StorePasswordFile "D:\firmas\store-pass.txt"
```

El número de compilación debe crecer en cada entrega; no reutilizar versiones.
Para automatizar la copia Windows a un NAS/directorio montado que sirva el VPS,
usar el script de despliegue. Primero simulación:

```powershell
./scripts/native/release/deploy-release.ps1 -ReleaseDirectory artifacts/Production/1.2.0-3/desktop -HostingDirectory "Z:\downloads\windows" -DownloadBaseUrl https://downloads.example.com/windows -WhatIf
```

Quitar -WhatIf y confirmar solo después de comprobar origen y destino. El script
comprueba hashes y firma, rechaza regresiones o cambio de identidad y publica
el MSIX antes de sustituir el descriptor estable. Ejecutar un solo publicador a la
vez. No configura SFTP/SSH, el servidor web, certificados TLS, MIME ni Play Console;
si el host no está montado, transferir manualmente primero el MSIX y luego el
descriptor. Verificar los archivos por HTTPS, configurar la descarga web y
registrar la versión en el panel SaaS. El panel no se modifica desde los scripts.
Las dependencias MSIX que pudieran existir deben validarse en una instalación limpia
antes de usar el descriptor en producción; comprobar WebView2 y las actualizaciones
entre versiones. No se considera completado el circuito real hasta disponer de
firma definitiva, hosting y dispositivos con operaciones offline.


### Migración de SDK y prueba de actualización

Desde la raíz, `dotnet --version` debe indicar 11.0.x; `global.json` admite parches y bandas de características de 11.0 sin previews. Instalar los workloads MAUI Windows/Android de nuevo para el nuevo SDK, no reutilizar la instalación de workloads de .NET 10. No se modifica la identidad de paquete, el canal, las claves locales ni los contratos de la API. iOS Blazor requiere 16.4+ y Mac Catalyst 17.0 (macOS 14+); Apple sigue pendiente de compilación/firma.

Para validar actualización sin borrar datos: partir de un MSIX/APK anterior de QA firmado con la **misma** identidad y clave privada, completar o anotar operaciones pendientes, instalar la compilación nueva con versión/código creciente y comprobar sesión restaurada online, diario pendiente recuperable e aislamiento de empresas, tema y preferencias. Windows: reutilizar `-CertificateThumbprint`; Android: reutilizar `-KeyStore`, `-KeyAlias` y ficheros de contraseña fuera del repo; instalar actualización con `adb install -r` del APK firmado con la misma clave. Los artefactos CI usan claves efímeras distintas y no permiten acreditar esta prueba de actualización; no desinstalar una app con operaciones de resultado incierto. No se requiere nueva migración SQL por cambiar de SDK.
