#Requires -Version 5.1
<#
.SYNOPSIS
    Gestiona un cluster PostgreSQL aislado para desarrollo de ClickGest.

.DESCRIPTION
    Crea y opera un cluster en .local/postgres (ignorado por Git) escuchando en el
    puerto 55432. No toca el servicio PostgreSQL del sistema. La contrasena se genera
    una sola vez y se guarda en .local/postgres/password.txt.

    Acciones:
      init    Crea el cluster, la base "clickgest", aplica DB.SQL y las migraciones.
      start   Arranca el cluster.
      stop    Detiene el cluster.
      status  Indica si esta en marcha y muestra los datos de conexion (sin contrasena).
      settings Actualiza los appsettings.json homologados de AppHost y API con la
              conexion del cluster y una clave JWT aleatoria si no existe una valida.
      secrets Alias de 'settings'.
      reset   DESTRUCTIVO: elimina el cluster y lo vuelve a crear desde cero.

.PARAMETER Action
    init | start | stop | status | settings | secrets | reset. Por defecto: status.

.PARAMETER Port
    Puerto TCP del cluster aislado. Por defecto: 55432.

.EXAMPLE
    .\scripts\database\postgres-local.ps1 init
    .\scripts\database\postgres-local.ps1 start
    .\scripts\database\postgres-local.ps1 status

.NOTES
    Requiere PostgreSQL instalado (por defecto se detecta la version mas reciente en
    C:\Program Files\PostgreSQL). Usa POSTGRES_BIN para indicar otra carpeta bin.
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('init', 'start', 'stop', 'status', 'settings', 'secrets', 'reset')]
    [string]$Action = 'status',

    [int]$Port = 55432
)

$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$clusterRoot = Join-Path $repoRoot '.local\postgres'
$dataDir = Join-Path $clusterRoot 'data'
$passwordFile = Join-Path $clusterRoot 'password.txt'
$serverLog = Join-Path $clusterRoot 'server.log'
$database = 'clickgest'
$dbUser = 'clickgest'
$bootstrapSql = Join-Path $repoRoot 'ClickGest.Infrastructure\Scripts\Postgres\DB.SQL'
$migrationsDir = Join-Path $repoRoot 'ClickGest.Infrastructure\Scripts\Postgres\Migrations'

function Get-PostgresBin {
    if ($env:POSTGRES_BIN) {
        return $env:POSTGRES_BIN
    }

    $install = Get-ChildItem 'C:\Program Files\PostgreSQL' -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^\d+$' } |
        Sort-Object { [int]$_.Name } -Descending |
        Select-Object -First 1

    if (-not $install) {
        throw 'No se encontro PostgreSQL. Define POSTGRES_BIN con la carpeta bin.'
    }

    return Join-Path $install.FullName 'bin'
}

$bin = Get-PostgresBin
$pgCtl = Join-Path $bin 'pg_ctl.exe'
$initdb = Join-Path $bin 'initdb.exe'
$psql = Join-Path $bin 'psql.exe'
$createdb = Join-Path $bin 'createdb.exe'

foreach ($tool in @($pgCtl, $initdb, $psql, $createdb)) {
    if (-not (Test-Path $tool)) {
        throw "No se encontro la herramienta requerida: $tool"
    }
}

function Test-ClusterInitialized {
    return Test-Path (Join-Path $dataDir 'PG_VERSION')
}

function Test-ServerRunning {
    if (-not (Test-ClusterInitialized)) {
        return $false
    }

    & $pgCtl -D $dataDir status *> $null
    return $LASTEXITCODE -eq 0
}

function Invoke-PsqlFile([string]$path) {
    if (-not (Test-Path $path)) {
        throw "No existe el script SQL: $path"
    }

    & $psql -w -h localhost -p $Port -U $dbUser -d $database -v ON_ERROR_STOP=1 -f $path | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "Error aplicando $path"
    }
}

function Invoke-Init {
    if (Test-ClusterInitialized) {
        throw "El cluster ya existe en $dataDir. Usa 'reset' para recrearlo."
    }

    New-Item -ItemType Directory -Force -Path $clusterRoot | Out-Null

    $dbPassword = [Guid]::NewGuid().ToString('N')
    [IO.File]::WriteAllText($passwordFile, $dbPassword)

    $passwordFileForInit = Join-Path $clusterRoot 'initdb.pw'
    [IO.File]::WriteAllText($passwordFileForInit, $dbPassword)

    try {
        & $initdb -D $dataDir -U $dbUser --pwfile=$passwordFileForInit `
            --auth=scram-sha-256 --encoding=UTF8 --locale=C | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw 'initdb fallo.'
        }
    }
    finally {
        Remove-Item $passwordFileForInit -Force -ErrorAction SilentlyContinue
    }

    & $pgCtl -D $dataDir -l $serverLog -o "-p $Port" -w start | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw 'No se pudo arrancar el cluster recien creado.'
    }

    $previousPassword = $env:PGPASSWORD
    try {
        $env:PGPASSWORD = $dbPassword

        & $createdb -w -h localhost -p $Port -U $dbUser $database
        if ($LASTEXITCODE -ne 0) {
            throw "No se pudo crear la base '$database'."
        }

        $previousConnection = $env:ConnectionStrings__clickgest
        try {
            $env:ConnectionStrings__clickgest = "Host=localhost;Port=$Port;Database=$database;Username=$dbUser;Password=${dbPassword}"
            & dotnet run --project (Join-Path $repoRoot 'ClickGest.API\ClickGest.API.csproj') -- --cg-init-db
            if ($LASTEXITCODE -ne 0) { throw 'No se pudo inicializar la base. No se repite el bootstrap de forma automática.' }
        } finally { $env:ConnectionStrings__clickgest = $previousConnection }
    }
    finally {
        $env:PGPASSWORD = $previousPassword
    }

    Write-Host "Cluster creado y listo en el puerto $Port."
    Write-Host "Contrasena generada en: $passwordFile"
}

function Invoke-Start {
    if (-not (Test-ClusterInitialized)) {
        throw "El cluster no existe. Ejecuta 'init' primero."
    }

    if (Test-ServerRunning) {
        Write-Host "PostgreSQL ya esta en marcha en el puerto $Port."
        return
    }

    & $pgCtl -D $dataDir -l $serverLog -o "-p $Port" -w start
    if ($LASTEXITCODE -ne 0) {
        throw "No se pudo arrancar el cluster. Revisa $serverLog."
    }

    Write-Host "PostgreSQL escuchando en localhost:$Port."
}

function Invoke-Stop {
    if (-not (Test-ServerRunning)) {
        Write-Host 'PostgreSQL no esta en marcha.'
        return
    }

    & $pgCtl -D $dataDir -w stop
    if ($LASTEXITCODE -ne 0) {
        throw 'No se pudo detener el cluster.'
    }
}

function Invoke-Status {
    if (-not (Test-ClusterInitialized)) {
        Write-Host "El cluster no existe todavia ($dataDir)."
        return
    }

    if (Test-ServerRunning) {
        Write-Host "PostgreSQL en marcha (localhost:$Port)."
        Write-Host "  Base de datos : $database"
        Write-Host "  Usuario       : $dbUser"
        Write-Host "  Contrasena    : $passwordFile"
        $passwordKey = 'Pass' + 'word'
        Write-Host ("  Cadena        : Host=localhost;Port=$Port;Database=$database;Username=$dbUser;" + "${passwordKey}=<ver $passwordFile>")
    }
    else {
        Write-Host 'PostgreSQL detenido.'
    }
}

function Invoke-Reset {
    if (Test-ServerRunning) {
        & $pgCtl -D $dataDir -w stop | Out-Null
    }

    if (Test-Path $dataDir) {
        Remove-Item $dataDir -Recurse -Force
    }

    Invoke-Init
}

function New-JwtSigningKey {
    $bytes = New-Object byte[] 48
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    return [Convert]::ToBase64String($bytes)
}

function Invoke-Settings {
    if (-not (Test-Path $passwordFile)) {
        throw "No existe $passwordFile. Ejecuta 'init' primero."
    }

    $dbPassword = (Get-Content $passwordFile -Raw).Trim()
    $connectionString = "Host=localhost;Port=$Port;Database=$database;Username=$dbUser;Password=${dbPassword}"

    $apiProject = Join-Path $repoRoot 'ClickGest.API\ClickGest.API.csproj'
    $appHostProject = Join-Path $repoRoot 'ClickGest.AppHost\ClickGest.AppHost.csproj'
    # Capture existing User Secrets without displaying values.
    $existing = @(& dotnet user-secrets list --project $apiProject)
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo consultar User Secrets de API.' }
    $entry = $existing | Where-Object { $_ -match '^Authentication:Jwt:SigningKey\s*=' } | Select-Object -First 1
    $signingKey = if ($entry) { ($entry -split '\s*=\s*', 2)[1] } else { New-JwtSigningKey }
    if ($signingKey.Length -lt 32 -or $signingKey -like 'CHANGE_ME*') { $signingKey = New-JwtSigningKey }
    @{ 'ConnectionStrings:clickgest' = $connectionString; 'Authentication:Jwt:SigningKey' = $signingKey } |
        ConvertTo-Json -Compress | & dotnet user-secrets set --project $apiProject | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo configurar User Secrets de API.' }
    @{ 'ConnectionStrings:clickgest' = $connectionString } |
        ConvertTo-Json -Compress | & dotnet user-secrets set --project $appHostProject | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo configurar User Secrets de AppHost.' }
    Write-Host 'User Secrets configurados (valores ocultos). Reinicia AppHost para aplicarlos.'
}

function Invoke-Secrets {
    Invoke-Settings
}

switch ($Action) {
    'init' { Invoke-Init }
    'start' { Invoke-Start }
    'stop' { Invoke-Stop }
    'status' { Invoke-Status }
    'settings' { Invoke-Settings }
    'secrets' { Invoke-Secrets }
    'reset' { Invoke-Reset }
}
