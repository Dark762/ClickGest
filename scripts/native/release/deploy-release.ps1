#requires -Version 7.0
# Publish Windows packages to an already mounted, operator-controlled HTTPS hosting directory.
[CmdletBinding(SupportsShouldProcess, ConfirmImpact='High')]
param(
    [Parameter(Mandatory)][string]$ReleaseDirectory,
    [Parameter(Mandatory)][string]$HostingDirectory,
    [Parameter(Mandatory)][string]$DownloadBaseUrl,
    [string]$SignTool = 'signtool.exe'
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../common/native-common.ps1"
Assert-ReleaseUrl $DownloadBaseUrl
if (!$IsWindows) { throw 'Windows with SignTool is required.' }
$src = (Resolve-Path -LiteralPath $ReleaseDirectory).Path
$dest = (Resolve-Path -LiteralPath $HostingDirectory).Path
$meta = Get-Content -LiteralPath (Join-Path $src 'release.json') -Raw | ConvertFrom-Json
if ($meta.platform -ne 'windows' -or $meta.environment -ne 'Production' -or
    $meta.version -notmatch '^\d{1,5}\.\d{1,5}\.\d{1,5}$' -or $meta.buildNumber -notmatch '^[1-9]\d{0,4}$') { throw 'Only production Windows releases can be deployed; use Play Console for Android.' }
$name = "ClickGest-$($meta.version)-$($meta.buildNumber)-win-x64.msix"
$descriptor = 'ClickGest.appinstaller'
foreach ($file in @($name,$descriptor)) {
    $record = @($meta.files | Where-Object name -eq $file)
    if ($record.Count -ne 1 -or (Get-FileHash -LiteralPath (Join-Path $src $file)).Hash -ne $record[0].sha256) { throw "Missing or invalid checksum: $file." }
}
Invoke-Checked $SignTool @('verify','/pa','/tw',(Join-Path $src $name)) | Out-Null
# Rebuild the descriptor from the verified signed package before publishing.
$tmp = Join-Path ([IO.Path]::GetTempPath()) "clickgest-$([guid]::NewGuid()).appinstaller"
$base = $DownloadBaseUrl.TrimEnd('/')
try {
    & "$PSScriptRoot/new-windows-appinstaller.ps1" -Package (Join-Path $src $name) -PackageUrl "$base/$name" -InstallerUrl "$base/$descriptor" -Output $tmp -SignTool $SignTool | Out-Null
    if ((Get-FileHash -LiteralPath $tmp).Hash -ne (Get-FileHash -LiteralPath (Join-Path $src $descriptor)).Hash) { throw 'Descriptor does not match signed package and hosting URL.' }
} finally { if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp } }
$targetPackage = Join-Path $dest $name
$targetDescriptor = Join-Path $dest $descriptor
[xml]$new = Get-Content -LiteralPath (Join-Path $src $descriptor) -Raw
if (Test-Path -LiteralPath $targetDescriptor) {
    [xml]$old = Get-Content -LiteralPath $targetDescriptor -Raw
    if ($old.AppInstaller.Uri -ne $new.AppInstaller.Uri -or $old.AppInstaller.MainPackage.Name -ne $new.AppInstaller.MainPackage.Name -or
        $old.AppInstaller.MainPackage.Publisher -ne $new.AppInstaller.MainPackage.Publisher -or
        [version]$old.AppInstaller.Version -ge [version]$new.AppInstaller.Version) { throw 'Existing release has a different identity/URL or equal/newer version.' }
}
if ((Test-Path -LiteralPath $targetPackage) -and (Get-FileHash -LiteralPath $targetPackage).Hash -ne (Get-FileHash -LiteralPath (Join-Path $src $name)).Hash) { throw 'A different package already exists at the immutable version URL.' }
if ($PSCmdlet.ShouldProcess($dest,"Publish $name and then activate $descriptor")) {
    if (!(Test-Path -LiteralPath $targetPackage)) { Copy-Item -LiteralPath (Join-Path $src $name) -Destination $targetPackage }
    if ((Get-FileHash -LiteralPath $targetPackage).Hash -ne (Get-FileHash -LiteralPath (Join-Path $src $name)).Hash) { throw 'Destination package checksum mismatch.' }
    $staging = Join-Path $dest ".$descriptor.$([guid]::NewGuid()).tmp"
    try {
        Copy-Item -LiteralPath (Join-Path $src $descriptor) -Destination $staging
        [IO.File]::Move($staging,$targetDescriptor,$true)
    } finally { if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging } }
    Write-Host "Published files locally. Verify external HTTPS availability, then register version in the SaaS panel: $base/$descriptor"
}
