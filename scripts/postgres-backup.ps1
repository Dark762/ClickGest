<#
.SYNOPSIS
  Backup PostgreSQL (custom format) or restore to a NEW disposable database.
  Uses native PostgreSQL tools on PATH and PGHOST/PGPORT/PGUSER/PGPASSFILE.
  Never restores into the source database. Keep backup files outside the repo.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('backup','restore')][string]$Action,
    [Parameter(Mandatory)][string]$File,
    [string]$Database = 'clickgest',
    [string]$RestoreDatabase
)
$ErrorActionPreference='Stop'
function Require-Tool([string]$Name) {
    if (-not (Get-Command $Name -ErrorAction SilentlyContinue)) { throw "No se encuentra $Name en PATH." }
}
function Check-Exit([string]$Message) {
    if ($LASTEXITCODE -ne 0) { throw $Message }
}
if ($Action -eq 'backup') {
    Require-Tool 'pg_dump'; Require-Tool 'pg_restore'
    if (Test-Path -LiteralPath $File) { throw 'El archivo ya existe. No se sobrescribirá.' }
    $target=[IO.Path]::GetFullPath($File)
    if (-not (Test-Path -LiteralPath ([IO.Path]::GetDirectoryName($target)))) { throw 'No existe la carpeta de destino.' }
    $partial=$target+'.partial-'+[Guid]::NewGuid().ToString('N')
    try {
        & pg_dump --format=custom --no-owner --no-acl "--dbname=$Database" "--file=$partial"
        Check-Exit 'Backup fallido.'
        & pg_restore --list $partial | Out-Null
        Check-Exit 'No se pudo leer el índice del backup.'
        Move-Item -LiteralPath $partial -Destination $target -ErrorAction Stop
        Write-Host 'Copia creada y legible. Verifica una restauración aislada.'
    } finally { if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial -Force } }
} else {
    Require-Tool 'createdb'; Require-Tool 'pg_restore'; Require-Tool 'psql'
    if ($RestoreDatabase -notmatch '^clickgest_restore_[a-z0-9_]{1,36}$' -or $RestoreDatabase -eq $Database) {
        throw 'Usa un nombre nuevo con prefijo clickgest_restore_.'
    }
    if (-not (Test-Path -LiteralPath $File -PathType Leaf)) { throw 'No existe el backup.' }
    $source=[IO.Path]::GetFullPath($File)
    & pg_restore --list $source | Out-Null
    Check-Exit 'El backup no es legible.'
    # createdb fails if it already exists; do not DROP a database on failure.
    & createdb "--maintenance-db=postgres" $RestoreDatabase
    Check-Exit 'No se pudo crear una base NUEVA. No se restauró ningún dato.'
    & pg_restore --exit-on-error --single-transaction --no-owner --no-acl "--dbname=$RestoreDatabase" $source
    Check-Exit 'Restauración fallida; conserva la base aislada para diagnóstico.'
    & psql "--dbname=$RestoreDatabase" -v ON_ERROR_STOP=1 -c 'SELECT count(*) AS empresas FROM management.tenants; SELECT count(*) AS usuarios FROM security.users;'
    Check-Exit 'Falló la comprobación de tablas restauradas.'
    Write-Host 'Restauración aislada completada. No se ha modificado la base de origen.'
}
