[CmdletBinding()]
param(
    [string]$Root = ""
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($Root)) {
    $Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
}

Push-Location $Root
try {
    $tracked = @(& git ls-files)
    if ($LASTEXITCODE -ne 0) {
        throw "No se pudo listar los archivos con git. Ejecuta el script dentro del repositorio."
    }

    $checks = @(
        @{ Name = "Contrasena inline en cadena de conexion"; Pattern = '(?i)\b(password|pwd)\s*=\s*[^;\s"''(){}]{4,}\s*(?:;|"\s*,?\s*$)' },
        @{ Name = "URI PostgreSQL con credenciales"; Pattern = '(?i)postgres(ql)?://[^/\s:]+:[^@\s]+@' },
        @{ Name = "Clave privada embebida"; Pattern = '-----BEGIN (RSA |EC |OPENSSH |DSA )?PRIVATE KEY-----' },
        @{ Name = "Clave JWT literal"; Pattern = '(?i)"SigningKey"\s*:\s*"[^"]{32,}"' },
        @{ Name = "Clave de acceso AWS"; Pattern = '\bAKIA[0-9A-Z]{16}\b' },
        @{ Name = "Cuenta de Azure Storage"; Pattern = '(?i)\bAccountKey\s*=\s*[A-Za-z0-9+/=]{20,}' },
        @{ Name = "Token o clave con valor literal"; Pattern = '(?i)\b(api[_-]?key|client[_-]?secret|access[_-]?token)\s*[:=]\s*["''][A-Za-z0-9_\-]{16,}["'']' }
    )

    # El propio escaner contiene patrones que parecen secretos.
    # La politica actual (opcion 1) permite secretos en los appsettings homologados
    # versionados de ClickGest.Shared/Configuration; se excluyen de la deteccion.
    $skip = @(
        'scripts/check-secrets.ps1'
    )

    $allowSecretConfig = '(?i)^ClickGest\.Shared/Configuration/(API|AppHost)/appsettings(\.[^/]+)?\.json$'

    $findings = New-Object System.Collections.Generic.List[object]

    foreach ($relativePath in $tracked) {
        $normalized = $relativePath -replace '\\', '/'
        if ($skip -contains $normalized) { continue }
        # Opcion 1: API y AppHost guardan su conexion y clave JWT en los appsettings homologados.
        if ($normalized -match $allowSecretConfig) { continue }
        if ($normalized -match '(?i)(^|/)appsettings(?:\.[^/]+)?\.Private\.json$') {
            $findings.Add([pscustomobject]@{ File = $normalized; Line = 1; Rule = "Archivo privado versionado" })
            continue
        }

        $fullPath = Join-Path $Root $relativePath
        if (-not (Test-Path -LiteralPath $fullPath -PathType Leaf)) { continue }

        if ($normalized -match '(?i)\.(png|jpe?g|gif|ico|webp|pdf|zip|gz|7z|rar|dll|exe|pdb|nupkg|snk|pfx|p12|keystore|jks|ttf|otf|woff2?|eot|mp3|mp4|mov|avi)$') { continue }

        $lineNumber = 0
        try {
            foreach ($line in Get-Content -LiteralPath $fullPath -ErrorAction Stop) {
                $lineNumber++

                # Los placeholders y ejemplos no son secretos reales.
                if ($line -match '(?i)CHANGE_ME|__SET|YOUR_|\$\{|\$\(|PLACEHOLDER|example\.com') { continue }

                if ($normalized -match '(?i)(^|/)appsettings(?:\.[^/]+)?\.json' -and
                    $line -match '(?i)"Password"\s*:\s*"[^"]+"') {
                    $findings.Add([pscustomobject]@{
                        File = $normalized
                        Line = $lineNumber
                        Rule = "Contrasena literal en appsettings"
                    })
                    continue
                }

                foreach ($check in $checks) {
                    if ($line -match $check.Pattern) {
                        $findings.Add([pscustomobject]@{
                            File = $normalized
                            Line = $lineNumber
                            Rule = $check.Name
                        })
                        break
                    }
                }
            }
        }
        catch {
            Write-Warning "No se pudo leer $normalized"
        }
    }

    if ($findings.Count -gt 0) {
        Write-Host "Se detectaron posibles secretos versionados:" -ForegroundColor Red
        foreach ($finding in $findings) {
            Write-Host ("  {0}:{1} -> {2}" -f $finding.File, $finding.Line, $finding.Rule)
        }
        Write-Host "No se imprime el valor detectado. Revisa la politica de secretos del repositorio y rota la credencial si es real." -ForegroundColor Yellow
        exit 1
    }

    Write-Host ("OK: {0} archivos versionados revisados. No se detectaron secretos." -f $tracked.Count) -ForegroundColor Green
    exit 0
}
finally {
    Pop-Location
}
