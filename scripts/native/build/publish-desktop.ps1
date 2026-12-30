#requires -Version 7.0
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
$target = 'net10.0-windows10.0.19041.0'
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
