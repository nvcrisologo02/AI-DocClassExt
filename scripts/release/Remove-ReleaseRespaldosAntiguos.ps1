<#
.SYNOPSIS
    Borra las tablas de respaldo antiguas que dejan las releases en la base de datos.

.DESCRIPTION
    Lista las tablas de dbo y borra (DROP TABLE, una a una) las copias de respaldo que devuelve
    Select-ReleaseRespaldoAntiguo: nombre con el patron <Tabla>__rel_<digitos>,
    <Tabla>__bak_configseed_build<digitos> o <Tabla>__bak_<yyyyMMdd>_<HHmmss[fff]>, con la tabla base
    existente, con mas de -DiasRetencion dias (sys.tables.create_date) y que no son del run en curso
    (-BuildId). La antiguedad se calcula en el servidor SQL, no en el agente.

    Si un borrado falla (o la tabla esta bloqueada mas de 30 s) se anota y se sigue con los demas. Escribe respaldos-borrados.json en -OutDir
    (tabla, fechaCreacion, filas, resultado y error), tambien cuando no hay nada que borrar.
    Codigo 0 si todo va bien o no hay nada que borrar; 2 si falla una validacion, el listado o
    algun borrado.

    No toca la copia completa DocumentIA-prerel-<fecha> del camino manual.

.PARAMETER Server
    Servidor SQL (con o sin .database.windows.net).

.PARAMETER Database
    Base de datos.

.PARAMETER BuildId
    Identificador de la build en curso (solo digitos); sus copias nunca se borran.

.PARAMETER OutDir
    Carpeta donde se escribe respaldos-borrados.json (se crea si no existe).

.PARAMETER DiasRetencion
    Antiguedad minima, en dias, para borrar una copia. Por defecto 7; minimo 1.

.PARAMETER Simular
    Lista lo que se borraria sin borrar nada (resultado "simulada").

.EXAMPLE
    pwsh -NoProfile -File ./scripts/release/Remove-ReleaseRespaldosAntiguos.ps1 -Server srbsqldevdocai -Database DocumentIA -BuildId 12345 -OutDir ./out -Simular
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Server,
    [Parameter(Mandatory)][string]$Database,
    [Parameter(Mandatory)][string]$BuildId,
    [Parameter(Mandatory)][string]$OutDir,
    [int]$DiasRetencion = 7,
    [switch]$Simular
)

$ErrorActionPreference = 'Stop'
if (-not (Get-Module ReleaseCommon)) { Import-Module (Join-Path $PSScriptRoot 'ReleaseCommon.psm1') }

if ($BuildId -cnotmatch '^\d+$') {
    Write-Host "BuildId no valido (solo digitos): '$BuildId'"
    exit 2
}
if ($DiasRetencion -lt 1) {
    Write-Host "DiasRetencion no valido (minimo 1): $DiasRetencion"
    exit 2
}

# La antiguedad se calcula en el servidor para no depender del reloj ni de la zona horaria del agente.
$listado = @'
SELECT t.name AS Nombre, t.create_date AS FechaCreacion,
       DATEDIFF(MINUTE, t.create_date, GETDATE()) AS EdadMinutos,
       (SELECT SUM(p.rows) FROM sys.partitions p WHERE p.object_id = t.object_id AND p.index_id IN (0, 1)) AS Filas
FROM sys.tables t
WHERE t.schema_id = SCHEMA_ID('dbo')
'@

try {
    $res = Invoke-ReleaseSql -Server $Server -Database $Database -Query $listado
}
catch {
    Write-Host "No se pudo listar las tablas de ${Database}: $($_.Exception.Message)"
    exit 2
}
$filasListado = if ($res -is [System.Data.DataTable]) { @($res.Rows) } else { @($res) }
$tablas = @(foreach ($f in $filasListado) {
        $filas = $f.Filas
        if ($null -eq $filas -or $filas -is [System.DBNull]) { $filas = 0 }
        [pscustomobject]@{
            Nombre        = [string]$f.Nombre
            FechaCreacion = [datetime]$f.FechaCreacion
            EdadMinutos   = [long]$f.EdadMinutos
            Filas         = [long]$filas
        }
    })

$candidatas = @(Select-ReleaseRespaldoAntiguo -Tablas $tablas -BuildId $BuildId -DiasRetencion $DiasRetencion)

$resultado = @()
$errores = 0
foreach ($c in $candidatas) {
    $estado = 'borrada'
    $mensaje = $null
    if ($c.Nombre -cnotmatch '^[A-Za-z0-9_]+$') {
        $estado = 'error'
        $mensaje = 'nombre no valido'
    }
    elseif ($Simular) {
        $estado = 'simulada'
    }
    else {
        try {
            # LOCK_TIMEOUT: si otra sesion tiene bloqueada la tabla, el borrado falla a los 30 s en vez de
            # esperar hasta el CommandTimeout (600 s) y agotar el tiempo del job.
            $null = Invoke-ReleaseSql -Server $Server -Database $Database -Query "SET LOCK_TIMEOUT 30000; DROP TABLE [dbo].[$($c.Nombre)]"
        }
        catch {
            $estado = 'error'
            $mensaje = [string]$_.Exception.Message
        }
    }
    if ($estado -eq 'error') { $errores++ }
    $fecha = $c.FechaCreacion.ToString('yyyy-MM-ddTHH:mm:ss')
    $linea = "Respaldo $($c.Nombre) (creada $fecha, $($c.Filas) filas): $estado"
    if ($mensaje) { $linea += " - $mensaje" }
    Write-Host $linea
    $resultado += [pscustomobject]@{ tabla = $c.Nombre; fechaCreacion = $fecha; filas = $c.Filas; resultado = $estado; error = $mensaje }
}

if ($candidatas.Count -eq 0) { Write-Host "Sin respaldos de mas de $DiasRetencion dias que borrar." }

if (-not (Test-Path -LiteralPath $OutDir)) { $null = New-Item -ItemType Directory -Path $OutDir -Force }
ConvertTo-Json -InputObject @($resultado) -Depth 3 | Set-Content -LiteralPath (Join-Path $OutDir 'respaldos-borrados.json') -Encoding utf8

if ($errores -gt 0) {
    Write-Host "##vso[task.logissue type=warning]Respaldos antiguos: $errores tabla(s) no se pudieron borrar; ver respaldos-borrados.json."
    exit 2
}
exit 0
