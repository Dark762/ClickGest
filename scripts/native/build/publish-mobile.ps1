#requires -Version 7.0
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
    $target = 'net10.0-android'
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
