# Produce an App Installer descriptor for an already signed production MSIX.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][uri]$PackageUrl,
    [Parameter(Mandatory)][uri]$InstallerUrl,
    [Parameter(Mandatory)][string]$Output,
    [string]$SignTool = 'signtool.exe'
)
$ErrorActionPreference = 'Stop'
foreach ($uri in @($PackageUrl,$InstallerUrl)) {
    if (!$uri.IsAbsoluteUri -or $uri.Scheme -ne 'https' -or $uri.IsLoopback -or
        $uri.UserInfo -or $uri.Query -or $uri.Fragment) { throw 'Use an HTTPS release URL without credentials or query.' }
}
if (!$PackageUrl.AbsolutePath.EndsWith('.msix',[StringComparison]::OrdinalIgnoreCase) -or
    !$InstallerUrl.AbsolutePath.EndsWith('.appinstaller',[StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid release file extensions.' }
$path = (Resolve-Path -LiteralPath $Package).Path
& $SignTool verify /pa $path
if ($LASTEXITCODE -ne 0) { throw 'MSIX signature verification failed.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($path)
try {
    $entry = $archive.GetEntry('AppxManifest.xml')
    if (!$entry -or !$archive.GetEntry('AppxSignature.p7x')) { throw 'Invalid package.' }
    $reader = [IO.StreamReader]::new($entry.Open())
    try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
    $identity = $manifest.Package.Identity
    if ($identity.Name -ne 'com.clickgest.mobile' -or $identity.Publisher -match 'ClickGest Test' -or
        [string]::IsNullOrWhiteSpace($identity.Publisher) -or $identity.ProcessorArchitecture -ne 'x64') {
        throw 'Expected signed production ClickGest x64 package (not QA).'
    }
    $version = [version]$identity.Version
    if ($version -le [version]'0.0.0.0') { throw 'Version must increase.' }
} finally { $archive.Dispose() }
$ns = 'http://schemas.microsoft.com/appx/appinstaller/2021'
$xml = [System.Xml.XmlDocument]::new()
$root = $xml.CreateElement('AppInstaller',$ns)
$xml.AppendChild($root) | Out-Null
$root.SetAttribute('Uri',$InstallerUrl.AbsoluteUri)
$root.SetAttribute('Version',$identity.Version)
$main = $xml.CreateElement('MainPackage',$ns)
$main.SetAttribute('Name',$identity.Name)
$main.SetAttribute('Publisher',$identity.Publisher)
$main.SetAttribute('Version',$identity.Version)
$main.SetAttribute('ProcessorArchitecture','x64')
$main.SetAttribute('Uri',$PackageUrl.AbsoluteUri)
$root.AppendChild($main) | Out-Null
$settings = $xml.CreateElement('UpdateSettings',$ns)
$launch = $xml.CreateElement('OnLaunch',$ns)
$launch.SetAttribute('HoursBetweenUpdateChecks','4')
$launch.SetAttribute('ShowPrompt','true')
$launch.SetAttribute('UpdateBlocksActivation','false')
$settings.AppendChild($launch) | Out-Null
$settings.AppendChild($xml.CreateElement('AutomaticBackgroundTask',$ns)) | Out-Null
$root.AppendChild($settings) | Out-Null
$xml.Save($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output))
Get-FileHash -LiteralPath $Output -Algorithm SHA256
