#requires -Version 7.0
<#
.SYNOPSIS
    Compila un MSIX firmado de ClickGest para Windows x64.
.DESCRIPTION
    Solo Windows. En Test genera un MSIX QA, certificado público y huella. En Production genera MSIX firmado y descriptor .appinstaller. Ambos generan release.json y SHA256SUMS.txt. No instala, despliega ni registra versiones en SaaS.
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

.EXAMPLE
    .\publish-desktop.ps1 -Version '1.2.1' -BuildNumber 4

.EXAMPLE
    .\publish-desktop.ps1 -Version '1.2.2' -BuildNumber 5 -OutputDirectory 'D:\artefactos\windows-1.2.2'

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
    [string]$DownloadBaseUrl,
    [string]$CertificateThumbprint,
    [string]$SignTool = 'signtool.exe',
    [string]$TimestampServer = 'http://timestamp.digicert.com'
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../common/native-common.ps1"
Initialize-NativeRelease $Version $BuildNumber $Environment $ApiUrl $WebUrl
if (!$IsWindows) { throw 'Windows is required for MSIX packaging.' }
if (!$OutputDirectory) { $OutputDirectory = Join-Path $RepoRoot "artifacts/$Environment/$Version-$BuildNumber/desktop" }
if ($Environment -eq 'Production') {
    Assert-ReleaseUrl $DownloadBaseUrl
    if (!$CertificateThumbprint) { throw 'Production requires a code-signing certificate thumbprint in CurrentUser\My.' }
}
if ($CertificateThumbprint) {
    if ($CertificateThumbprint -notmatch '^[A-Fa-f0-9]{40}$') { throw 'Invalid certificate thumbprint.' }
    $cert = Get-Item -LiteralPath "Cert:\CurrentUser\My\$CertificateThumbprint"
} elseif ($Environment -eq 'Test') {
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=ClickGest Test' -CertStoreLocation 'Cert:\CurrentUser\My' -NotAfter (Get-Date).AddDays(90)
}
if (!$cert.HasPrivateKey -or $cert.NotAfter -le (Get-Date)) { throw 'Signing certificate is expired or has no private key.' }
[xml]$sourceManifest = Get-Content -LiteralPath (Join-Path (Split-Path $NativeProject) 'Platforms/Windows/Package.appxmanifest') -Raw
if ($sourceManifest.Package.Identity.Publisher -ne $cert.Subject) { throw 'Manifest Publisher must match the signing certificate subject. For production configure the definitive Publisher in your release checkout.' }
if (($Environment -eq 'Test' -and $cert.Subject -ne 'CN=ClickGest Test') -or
    ($Environment -eq 'Production' -and $cert.Subject -match 'ClickGest Test')) { throw 'QA and production signing identities must remain separate.' }
$out = New-ReleaseDirectory $OutputDirectory
$stage = Join-Path $out 'package-build'
New-Item -ItemType Directory -Path $stage | Out-Null
$target = 'net11.0-windows10.0.19041.0'
Push-Location $RepoRoot
try {
    $args = @('publish',$NativeProject,'-c','Release','-f',$target,"-p:ClickGestNativeTarget=$target",
        '-p:WindowsPackageType=MSIX','-p:RuntimeIdentifierOverride=win-x64','-p:AppxPackageSigningEnabled=true',
        "-p:PackageCertificateThumbprint=$($cert.Thumbprint)",'-p:AppxBundle=Never','-p:GenerateAppxPackageOnBuild=true',
        '-p:SelfContained=true','-p:WindowsAppSDKSelfContained=true',"-p:AppxPackageDir=$stage/") + $BuildArgs
    if ($Environment -eq 'Production') {
        $args += @("-p:AppxPackageSigningTimestampServerUrl=$TimestampServer",'-p:AppxPackageSigningTimestampDigestAlgorithm=SHA256')
    }
    Invoke-Checked dotnet $args
} finally { Pop-Location }
$packages = @(Get-ChildItem -LiteralPath $stage -Recurse -Filter *.msix -File | Where-Object { $_.FullName -notmatch '[\\/]Dependencies[\\/]' })
if ($packages.Count -ne 1) { throw "Expected one app MSIX, found $($packages.Count)." }
$package = $packages[0]
$zip = [IO.Compression.ZipFile]::OpenRead($package.FullName)
try {
    if (!$zip.GetEntry('AppxSignature.p7x')) { throw 'MSIX signature missing.' }
    $reader = [IO.StreamReader]::new($zip.GetEntry('AppxManifest.xml').Open())
    try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
    if ($manifest.Package.Identity.Name -ne $PackageId -or $manifest.Package.Identity.Publisher -ne $cert.Subject -or
        $manifest.Package.Identity.ProcessorArchitecture -ne 'x64') { throw 'Unexpected MSIX identity.' }
} finally { $zip.Dispose() }
if ($Environment -eq 'Test') { $name = 'ClickGest-Test-win-x64.msix' } else { $name = "ClickGest-$Version-$BuildNumber-win-x64.msix" }
Copy-Item -LiteralPath $package.FullName -Destination (Join-Path $out $name)
$dependencies = Join-Path $package.Directory.FullName 'Dependencies'
if (Test-Path -LiteralPath $dependencies) { Copy-Item -LiteralPath $dependencies -Destination $out -Recurse }
$names = @($name)
if ($Environment -eq 'Test') {
    Export-Certificate -Cert $cert -FilePath (Join-Path $out 'ClickGest-Test.cer') | Out-Null
    $cert.Thumbprint | Set-Content (Join-Path $out 'certificate-thumbprint.txt')
    (Get-FileHash -LiteralPath (Join-Path $out $name)).Hash | Set-Content (Join-Path $out 'SHA256.txt')
    $names += 'ClickGest-Test.cer'
} else {
    Invoke-Checked $SignTool @('verify','/pa','/tw',(Join-Path $out $name))
    $base = $DownloadBaseUrl.TrimEnd('/')
    & "$PSScriptRoot/../release/new-windows-appinstaller.ps1" -Package (Join-Path $out $name) -PackageUrl "$base/$name" -InstallerUrl "$base/ClickGest.appinstaller" -Output (Join-Path $out 'ClickGest.appinstaller') -SignTool $SignTool
    $names += 'ClickGest.appinstaller'
}
Remove-Item -LiteralPath $stage -Recurse -Force
Copy-Item (Join-Path $RepoRoot 'docs/guias/instaladores-nativos.md') $out
Write-ReleaseMetadata $out 'windows' $Environment $Version $BuildNumber $names
Write-Host "Windows release: $out"
