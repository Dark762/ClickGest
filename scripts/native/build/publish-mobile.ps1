#requires -Version 7.0
<#
.SYNOPSIS
    Compila un paquete Android firmado de ClickGest.
.DESCRIPTION
    En Windows o Linux con .NET 11 y herramientas Android. Test genera un APK ARM64 con identidad QA; Production genera un AAB firmado para Play Console. Ambos generan release.json, SHA256SUMS.txt y signing-info.txt. No instala, sube a Google Play ni registra versiones en SaaS.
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

.PARAMETER OutputDirectory
    Ruta de salida nueva (relativa a la carpeta actual o absoluta). Se rechaza cualquier ruta existente, aunque esté vacía.
    Obligatorio: No. Valor predeterminado: artifacts/<Environment>/<Version>-<BuildNumber>/<desktop|mobile>.

.PARAMETER ApiUrl
    URL HTTPS absoluta de la API, no loopback; sin credenciales, consulta, fragmento, espacios, coma ni punto y coma. En Test debe omitirse.
    Obligatorio: Solo Production. Valor predeterminado: —.

.PARAMETER WebUrl
    URL HTTPS absoluta del portal web con las mismas restricciones que ApiUrl. En Test debe omitirse.
    Obligatorio: Solo Production. Valor predeterminado: —.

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
    .\publish-mobile.ps1 -Version '1.2.1' -BuildNumber 4

.EXAMPLE
    .\publish-mobile.ps1 -Version '1.2.2' -BuildNumber 5 -AndroidSdk 'D:\SDK\Android' -JavaSdk 'D:\SDK\jdk-21'

.NOTES
    Guía completa: docs/guias/instaladores-nativos.md.
    No guardar claves privadas ni contraseñas en Git.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Version,
    [int]$BuildNumber = 1,
    [ValidateSet('Test','Production')][string]$Environment = 'Test',
    [string]$OutputDirectory,
    [string]$ApiUrl,
    [string]$WebUrl,
    [string]$KeyStore,
    [string]$KeyAlias,
    [string]$KeyPasswordFile,
    [string]$StorePasswordFile,
    [string]$AndroidSdk = $env:ANDROID_HOME,
    [string]$JavaSdk = $env:JAVA_HOME
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../common/native-common.ps1"
Initialize-NativeRelease $Version $BuildNumber $Environment $ApiUrl $WebUrl
if (!$OutputDirectory) { $OutputDirectory = Join-Path $RepoRoot "artifacts/$Environment/$Version-$BuildNumber/mobile" }
if (!$AndroidSdk) { $AndroidSdk = $env:ANDROID_SDK_ROOT }
if (!$AndroidSdk -or !$JavaSdk) { throw 'Set ANDROID_HOME and JAVA_HOME or pass AndroidSdk and JavaSdk.' }
$AndroidSdk = (Resolve-Path -LiteralPath $AndroidSdk).Path
$JavaSdk = (Resolve-Path -LiteralPath $JavaSdk).Path
$ext = if ($IsWindows) { '.exe' } else { '' }
$keytool = Join-Path $JavaSdk "bin/keytool$ext"
$jarsigner = Join-Path $JavaSdk "bin/jarsigner$ext"
$tools = Get-ChildItem (Join-Path $AndroidSdk 'build-tools') -Directory | Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' } | Sort-Object { [version]$_.Name } | Select-Object -Last 1
if (!$tools) { throw 'Install Android SDK build-tools.' }
if ($Environment -eq 'Production' -or $KeyStore) {
    if (!$KeyStore -or !$KeyAlias -or !$KeyPasswordFile -or !$StorePasswordFile) { throw 'Provide keystore, alias and both password files stored outside the repository.' }
    $KeyStore = (Resolve-Path -LiteralPath $KeyStore).Path
    $KeyPasswordFile = (Resolve-Path -LiteralPath $KeyPasswordFile).Path
    $StorePasswordFile = (Resolve-Path -LiteralPath $StorePasswordFile).Path
    foreach ($path in @($KeyStore,$KeyPasswordFile,$StorePasswordFile)) {
        if ($path.StartsWith("$RepoRoot$([IO.Path]::DirectorySeparatorChar)",[StringComparison]::OrdinalIgnoreCase) -or $path -match '[;,]') { throw 'Keep signing files outside the repository; no semicolons or commas in paths.' }
    }
    $keyPass = "file:$KeyPasswordFile"
    $storePass = "file:$StorePasswordFile"
}
$out = New-ReleaseDirectory $OutputDirectory
$stage = Join-Path $out 'package-build'
$temp = $null
$previous = $env:CLICKGEST_TEST_SIGNING_PASS
try {
    if (!$KeyStore) {
        $temp = Join-Path ([IO.Path]::GetTempPath()) "clickgest-sign-$([guid]::NewGuid())"
        New-Item -ItemType Directory -Path $temp | Out-Null
        $KeyStore = Join-Path $temp 'test.keystore'
        $KeyAlias = 'clickgest-test'
        $env:CLICKGEST_TEST_SIGNING_PASS = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
        Invoke-Checked $keytool @('-genkeypair','-keystore',$KeyStore,'-storepass:env','CLICKGEST_TEST_SIGNING_PASS','-keypass:env','CLICKGEST_TEST_SIGNING_PASS','-alias',$KeyAlias,'-keyalg','RSA','-keysize','2048','-validity','365','-dname','CN=ClickGest Test','-storetype','PKCS12')
        $keyPass = $storePass = 'env:CLICKGEST_TEST_SIGNING_PASS'
    }
    $format = if ($Environment -eq 'Test') { 'apk' } else { 'aab' }
    $target = 'net11.0-android'
    $args = @('publish',$NativeProject,'-c','Release','-f',$target,'-o',$stage,"-p:ClickGestNativeTarget=$target",
        "-p:AndroidPackageFormats=$format",'-p:AndroidKeyStore=true',"-p:AndroidSigningKeyStore=$KeyStore",
        "-p:AndroidSigningKeyAlias=$KeyAlias","-p:AndroidSigningKeyPass=$keyPass","-p:AndroidSigningStorePass=$storePass",
        "-p:AndroidSdkDirectory=$AndroidSdk","-p:JavaSdkDirectory=$JavaSdk") + $BuildArgs
    if ($Environment -eq 'Test') { $args += @('-r','android-arm64') }
    Push-Location $RepoRoot
    try { Invoke-Checked dotnet $args } finally { Pop-Location }
    $packages = @(Get-ChildItem -LiteralPath $stage -Recurse -Filter "*-Signed.$format" -File)
    if ($packages.Count -ne 1) { throw "Expected one signed $format, found $($packages.Count)." }
    if ($format -eq 'apk') {
        $name = 'ClickGest-Test-Android.apk'
        $signer = Join-Path $tools.FullName $(if ($IsWindows) { 'apksigner.bat' } else { 'apksigner' })
        Invoke-Checked $signer @('verify','--verbose','--print-certs',$packages[0].FullName) | Tee-Object -FilePath (Join-Path $out 'signing-info.txt')
        $badging = & (Join-Path $tools.FullName "aapt$ext") dump badging $packages[0].FullName
        if ($LASTEXITCODE -ne 0 -or !($badging -match "package: name='$PackageId' versionCode='$BuildNumber' versionName='$Version'")) { throw 'Unexpected APK identity/version.' }
    } else {
        $name = "ClickGest-$Version-$BuildNumber-Android.aab"
        # Verify the JAR signature and require an embedded signer (not an unsigned archive).
        $verification = & $jarsigner '-J-Duser.language=en' -verify $packages[0].FullName
        if ($LASTEXITCODE -ne 0 -or !($verification -match '^\s*jar verified\.')) { throw 'AAB signature verification failed.' }
        Invoke-Checked $keytool @('-printcert','-jarfile',$packages[0].FullName) | Set-Content (Join-Path $out 'signing-info.txt')
    }
    Copy-Item -LiteralPath $packages[0].FullName -Destination (Join-Path $out $name)
    Remove-Item -LiteralPath $stage -Recurse -Force
    Copy-Item (Join-Path $RepoRoot 'docs/guias/instaladores-nativos.md') $out
    Write-ReleaseMetadata $out 'android' $Environment $Version $BuildNumber @($name)
    if ($format -eq 'apk') { "$( (Get-FileHash -LiteralPath (Join-Path $out $name)).Hash.ToLowerInvariant())  $name" | Set-Content (Join-Path $out 'SHA256.txt') }
    Write-Host "Android release: $out"
} finally {
    $env:CLICKGEST_TEST_SIGNING_PASS = $previous
    if ($temp -and (Test-Path -LiteralPath $temp)) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
