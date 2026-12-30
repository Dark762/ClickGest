# Instaladores de prueba de ClickGest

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
`NativeDownloads__Windows__ReleaseUrl` (HTTPS directo a MSIX, MSIXBundle o ZIP),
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
