#requires -Version 7.0
<#
.SYNOPSIS
    Compila los instaladores de Windows y Android desde Windows.
.DESCRIPTION
    Ejecuta primero publish-desktop.ps1 y después publish-mobile.ps1; se detiene si falla el primero. No admite OutputDirectory ni selección de una sola plataforma. Utiliza las carpetas estándar; si una salida ya existe, no la sobrescribe. No despliega ni registra versiones en SaaS.
    Ejecutar con PowerShell 7 y .NET 11. Los ejemplos parten de scripts/native/build.

.PARAMETER Version
    Versión comercial MAJOR.MINOR.PATCH, tres enteros de 0 a 65535 sin ceros iniciales (excepto 0); no admite 0.0.0 ni sufijos como beta.
    Obligatorio: Sí. Valor predeterminado: —.

.PARAMETER BuildNumber
    Número de compilación entero de 1 a 65535. Incrementarlo en cada entrega para evitar regresiones de actualización.
    Obligatorio: No. Valor predeterminado: 1.

.PARAMETER Environment
    Test genera paquetes de QA para API local; Production genera MSIX y/o AAB para distribución comercial. No publica automáticamente.
    Obligatorio: No. Valor predeterminado: Test.

.PARAMETER ApiUrl
    URL HTTPS absoluta de la API, no loopback; sin credenciales, consulta, fragmento, espacios, coma ni punto y coma. En Test debe omitirse.
    Obligatorio: Solo Production. Valor predeterminado: —.

.PARAMETER WebUrl
    URL HTTPS absoluta del portal web con las mismas restricciones que ApiUrl. En Test debe omitirse.
    Obligatorio: Solo Production. Valor predeterminado: —.

.PARAMETER DownloadBaseUrl
    URL base HTTPS de descarga de Windows, con las mismas restricciones que ApiUrl. Se usa para las referencias del .appinstaller; no sube archivos. En Test no se usa.
    Obligatorio: Solo Production (Windows). Valor predeterminado: —.

.PARAMETER CertificateThumbprint
    Huella hexadecimal de 40 caracteres de un certificado en Cert:\CurrentUser\My con clave privada vigente. El Subject debe coincidir con Publisher del manifest. En Test debe ser CN=ClickGest Test; en Production no puede ser esa identidad.
    Obligatorio: Solo Production (Windows). Valor predeterminado: Certificado QA nuevo en Test.

.PARAMETER SignTool
    Nombre en PATH o ruta completa de SignTool del Windows SDK. En Production verifica el MSIX y participa en la generación del descriptor; en Test no se usa.
    Obligatorio: No. Valor predeterminado: signtool.exe.

.PARAMETER TimestampServer
    Servidor de sellado de tiempo para la firma MSIX de Production. En Test no se usa.
    Obligatorio: No. Valor predeterminado: http://timestamp.digicert.com.

.PARAMETER KeyStore
    Ruta del almacén de claves Android. Si se aporta, también se requieren KeyAlias, KeyPasswordFile y StorePasswordFile. Mantener fuera del repositorio y no incluir comas ni punto y coma en la ruta.
    Obligatorio: Production; opcional en Test. Valor predeterminado: Keystore temporal en Test.

.PARAMETER KeyAlias
    Alias de la clave de firma dentro del keystore. Usar el mismo alias y clave al probar una actualización; no reutilizar la clave de producción para QA.
    Obligatorio: Si se usa KeyStore. Valor predeterminado: clickgest-test (clave temporal QA).

.PARAMETER KeyPasswordFile
    Ruta al fichero local que contiene la contraseña de la clave (no la contraseña literal). Fuera del repo, sin comas ni punto y coma; acceso restringido.
    Obligatorio: Si se usa KeyStore. Valor predeterminado: —.

.PARAMETER StorePasswordFile
    Ruta al fichero local que contiene la contraseña del almacén (no la contraseña literal). Fuera del repo, sin comas ni punto y coma; acceso restringido.
    Obligatorio: Si se usa KeyStore. Valor predeterminado: —.

.PARAMETER AndroidSdk
    Ruta del SDK Android instalado, con build-tools. Si no se aporta ni se resuelve por variables de entorno, falla.
    Obligatorio: No, si está configurado. Valor predeterminado: $env:ANDROID_HOME; fallback ANDROID_SDK_ROOT.

.PARAMETER JavaSdk
    Ruta del JDK instalado (Java 21 según la guía). Debe contener keytool y jarsigner. Si no se aporta ni existe JAVA_HOME, falla.
    Obligatorio: No, si está configurado. Valor predeterminado: $env:JAVA_HOME.

.EXAMPLE
    .\publish-all.ps1 -Version '1.2.1' -BuildNumber 4

.EXAMPLE
    .\publish-all.ps1 -Version '1.2.2' -BuildNumber 5 -AndroidSdk 'D:\SDK\Android' -JavaSdk 'D:\SDK\jdk-21'

.NOTES
    Guía completa: docs/guias/instaladores-nativos.md.
    No guardar claves privadas ni contraseñas en Git.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [int]$BuildNumber = 1,
    [ValidateSet('Test','Production')][string]$Environment = 'Test',
    [string]$ApiUrl,
    [string]$WebUrl,
    [string]$DownloadBaseUrl,
    [string]$CertificateThumbprint,
    [string]$SignTool = 'signtool.exe',
    [string]$TimestampServer = 'http://timestamp.digicert.com',
    [string]$KeyStore,
    [string]$KeyAlias,
    [string]$KeyPasswordFile,
    [string]$StorePasswordFile,
    [string]$AndroidSdk = $env:ANDROID_HOME,
    [string]$JavaSdk = $env:JAVA_HOME
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Run publish-all on Windows; publish-mobile can run independently on Linux.' }
$common = @{ Version=$Version; BuildNumber=$BuildNumber; Environment=$Environment; ApiUrl=$ApiUrl; WebUrl=$WebUrl }
& "$PSScriptRoot/publish-desktop.ps1" @common -DownloadBaseUrl $DownloadBaseUrl -CertificateThumbprint $CertificateThumbprint -SignTool $SignTool -TimestampServer $TimestampServer
& "$PSScriptRoot/publish-mobile.ps1" @common -KeyStore $KeyStore -KeyAlias $KeyAlias -KeyPasswordFile $KeyPasswordFile -StorePasswordFile $StorePasswordFile -AndroidSdk $AndroidSdk -JavaSdk $JavaSdk
