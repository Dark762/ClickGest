# Shared release helpers. No GitHub dependency.
function Initialize-NativeRelease {
    param([string]$Version, [int]$BuildNumber, [string]$Environment, [string]$ApiUrl, [string]$WebUrl)
    $script:RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
    $script:NativeProject = Join-Path $RepoRoot 'App/ClickGest.App.Native/ClickGest.App.Native.csproj'
    if ($Version -notmatch '^(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$' -or
        ($Version.Split('.') | Where-Object { [int]$_ -gt 65535 }) -or $Version -eq '0.0.0') { throw 'Invalid MAJOR.MINOR.PATCH version.' }
    if ($BuildNumber -lt 1 -or $BuildNumber -gt 65535) { throw 'BuildNumber must be 1..65535.' }
    $script:BuildArgs = @("-p:ClickGestReleaseVersion=$Version", "-p:ClickGestBuildNumber=$BuildNumber")
    if ($Environment -eq 'Test') {
        if ($ApiUrl -or $WebUrl) { throw 'QA uses the built-in local configuration.' }
        $script:BuildArgs += '-p:ClickGestTestInstaller=true'
        $script:PackageId = 'com.clickgest.mobile.qa'
    } else {
        Assert-ReleaseUrl $ApiUrl
        Assert-ReleaseUrl $WebUrl
        $script:BuildArgs += @("-p:ClickGestApiBaseUrl=$ApiUrl", "-p:ClickGestWebBaseUrl=$WebUrl", '-p:ClickGestTestInstaller=false')
        $script:PackageId = 'com.clickgest.mobile'
    }
    Push-Location $RepoRoot
    try {
        if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
            throw 'dotnet not found. Install the .NET 11 SDK and reopen PowerShell.'
        }
        $sdkOutput = @(& dotnet --version)
        $sdkExit = $LASTEXITCODE
        $sdk = @($sdkOutput | Where-Object { $_ -match '^\d+\.\d+\.\d+(?:-[\w.-]+)?$' })
        if ($sdkExit -ne 0 -or $sdk.Count -ne 1 -or $sdk[0] -notmatch '^11\.0\.\d+$') {
            $installed = (& dotnet --list-sdks | Out-String).Trim()
            throw "ClickGest requires .NET 11 SDK (see global.json). Selected: $($sdkOutput -join ' '). Installed SDKs: $installed. Install with winget install Microsoft.DotNet.SDK.11 and reopen PowerShell."
        }
    } finally { Pop-Location }
}
function Assert-ReleaseUrl([string]$Value) {
    $uri = $null
    if (![uri]::TryCreate($Value,[UriKind]::Absolute,[ref]$uri) -or $uri.Scheme -ne 'https' -or
        $uri.IsLoopback -or $uri.UserInfo -or $uri.Query -or $uri.Fragment -or $Value -match '[;,\s]') { throw 'An external HTTPS URL without credentials, query or fragment is required.' }
}
function New-ReleaseDirectory([string]$OutputDirectory) {
    $path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
    if (Test-Path -LiteralPath $path) { throw "Output already exists: $path. Select a new directory." }
    New-Item -ItemType Directory -Path $path -ErrorAction Stop | Out-Null
    return $path
}
function Invoke-Checked([string]$Program,[string[]]$Arguments) {
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Program failed (exit $LASTEXITCODE)." }
}
function Write-ReleaseMetadata([string]$Directory,[string]$Platform,[string]$Environment,[string]$Version,[int]$BuildNumber,[string[]]$Names) {
    $files = @($Names | ForEach-Object {
        $hash = Get-FileHash -LiteralPath (Join-Path $Directory $_) -Algorithm SHA256
        [ordered]@{ name = $_; sha256 = $hash.Hash.ToLowerInvariant() }
    })
    $files | ForEach-Object { "$($_.sha256)  $($_.name)" } | Set-Content (Join-Path $Directory 'SHA256SUMS.txt') -Encoding ascii
    [ordered]@{ platform = $Platform; environment = $Environment; version = $Version; buildNumber = $BuildNumber; files = $files } |
        ConvertTo-Json -Depth 5 | Set-Content (Join-Path $Directory 'release.json') -Encoding utf8
}
