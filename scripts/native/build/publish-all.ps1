#requires -Version 7.0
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
