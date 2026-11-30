<#
.SYNOPSIS
    Compone el resumen de la release que se muestra en las tres aprobaciones de la pipeline Release.

.DESCRIPTION
    Lee el manifiesto del entorno con Get-ReleaseManifest.ps1 (pasos ya filtrados por entorno) y el
    fichero cambios.md que esta junto a el (solo cuentan las lineas que empiezan por "- "). Escribe en
    la salida el texto sin escapar:

        Que se despliega (<version> a <entorno>):
        - <vineta de cambios.md>
        Pasos de configuracion del manifiesto en <entorno>:
        - <tipo> <ruta> [<argumentos con <env> sustituido>] [(plantilla <p>)]
        Embeddings: <version>, modo <modo>, restringido <restringidoModo>

    Sin cambios.md: en pre y prod lanza una excepcion (no se pide aprobacion de una release sin
    resumen); en dev pone "- sin resumen de cambios". Sin pasos: "- ninguno". Si el texto supera
    -MaxCaracteres, quita vinetas de cambios desde el final (nunca pasos) y anade la remision a
    docs/releases/<version>/release.md. Nunca publica valores de app settings ni secretos: solo lo que dice
    el manifiesto y cambios.md.

.PARAMETER UnaLinea
    Une las lineas con " | " en lugar de saltos de linea (reserva si el panel de aprobacion no los pinta).

.EXAMPLE
    pwsh -NoProfile -File ./scripts/release/New-ReleaseResumenAprobacion.ps1 -Environment pre
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('dev', 'pre', 'prod')][string]$Environment,
    [string]$RepoRoot,
    [int]$MaxCaracteres = 2000,
    [switch]$UnaLinea
)

$ErrorActionPreference = 'Stop'
if (-not $RepoRoot) { $RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..' '..')).Path }

$m = & (Join-Path $PSScriptRoot 'Get-ReleaseManifest.ps1') -Environment $Environment -RepoRoot $RepoRoot
$version = [string]$m.version

# Cambios en lenguaje de negocio.
$cambiosPath = Join-Path (Split-Path -Parent $m.manifestPath) 'cambios.md'
$vinetas = @()
if (Test-Path -LiteralPath $cambiosPath -PathType Leaf) {
    $texto = [System.IO.File]::ReadAllText($cambiosPath, [System.Text.Encoding]::UTF8).TrimStart([char]0xFEFF)
    $vinetas = @($texto -split '\r?\n' | Where-Object { $_.StartsWith('- ') } | ForEach-Object { $_.TrimEnd() })
}
elseif ($Environment -ne 'dev') {
    throw "Falta '$cambiosPath': en $Environment la release necesita cambios.md con el resumen de cambios para las aprobaciones."
}
$sinCambios = ($vinetas.Count -eq 0)
if ($sinCambios -and $Environment -ne 'dev') {
    throw "'$cambiosPath' no tiene vinetas ('- ' al principio de linea): en $Environment las aprobaciones necesitan el resumen de cambios."
}
if ($sinCambios) { $vinetas = @('- sin resumen de cambios') }

# Pasos del manifiesto del entorno.
$lineasPasos = @(foreach ($p in @($m.pasos)) {
        $l = "- $($p.tipo) $($p.ruta)"
        if (-not [string]::IsNullOrWhiteSpace([string]$p.argumentos)) { $l += ' ' + ([string]$p.argumentos).Replace('<env>', $Environment) }
        if (-not [string]::IsNullOrWhiteSpace([string]$p.plantilla)) { $l += " (plantilla $($p.plantilla))" }
        $l
    })
if ($lineasPasos.Count -eq 0) { $lineasPasos = @('- ninguno') }

$cola = @("Pasos de configuracion del manifiesto en ${Environment}:") + $lineasPasos
if ($null -ne $m.embeddings) {
    $e = $m.embeddings
    $partes = @()
    if ($e.PSObject.Properties.Name -contains 'version') { $partes += [string]$e.version }
    if ($e.PSObject.Properties.Name -contains 'modo') { $partes += "modo $($e.modo)" }
    if ($e.PSObject.Properties.Name -contains 'restringidoModo') { $partes += "restringido $($e.restringidoModo)" }
    if ($partes.Count -gt 0) { $cola += 'Embeddings: ' + ($partes -join ', ') }
}

$separador = if ($UnaLinea) { ' | ' } else { "`n" }
$cabecera = "Que se despliega ($version a ${Environment}):"
$remision = "(lista completa en docs/releases/$version/release.md)"

function Join-Resumen([string[]]$Cambios, [bool]$ConRemision) {
    $l = @($cabecera) + $Cambios
    if ($ConRemision) { $l += $remision }
    return (($l + $cola) -join $separador)
}

$n = $vinetas.Count
$resumen = Join-Resumen $vinetas $false
if (-not $sinCambios -and $resumen.Length -gt $MaxCaracteres) {
    do {
        $n--
        $resumen = Join-Resumen @($vinetas | Select-Object -First $n) $true
    } while ($n -gt 0 -and $resumen.Length -gt $MaxCaracteres)
}

Write-Output $resumen
