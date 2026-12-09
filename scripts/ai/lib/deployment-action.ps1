<#
.SYNOPSIS
    Decision por deployment de apply-deployments.ps1 y cuerpo ARM de un
    deployment de modelo. Funciones puras, sin llamadas a Azure, para poder
    probarlas con Pester (scripts/ai/tests/deployment-action.Tests.ps1).

.DESCRIPTION
    La carga apply-deployments.ps1 con ". $PSScriptRoot/lib/deployment-action.ps1".

      - Get-DeploymentDiff: claves (model, version, sku, capacity) en las que
        el deployment existente (respuesta ARM) difiere del declarado
        (entrada de accounts.<cuenta> en infra/ai/deployments.<env>.json).
      - Resolve-DeploymentAction: create (no existe), ok (identico),
        recreate (solo difiere el sku y se ha pedido -RecreateOnSkuChange)
        o differs (cualquier otra diferencia, o sku distinto sin el switch).
      - Wait-DeploymentDeleted: espera al 404 del GET tras un DELETE.
      - New-DeploymentBody: cuerpo del PUT de
        Microsoft.CognitiveServices/accounts/<cuenta>/deployments/<nombre>;
        conserva raiPolicyName y versionUpgradeOption del deployment anterior
        cuando se pasan.
      - Resolve-RecreateOutcome: accion final de un recreate a partir del
        resultado del PUT nuevo y, si hubo, del de la restauracion:
        recreated, timeout (sin vuelta atras), rolled-back o rollback-failed.
#>

function Get-DeploymentDiff {
    param($Existing, $Desired)
    $diff = @()
    if ($Existing.properties.model.name -ne $Desired.model) { $diff += 'model' }
    if ([string]$Existing.properties.model.version -ne [string]$Desired.version) { $diff += 'version' }
    if ($Existing.sku.name -ne $Desired.sku) { $diff += 'sku' }
    if ([int]$Existing.sku.capacity -ne [int]$Desired.capacity) { $diff += 'capacity' }
    return $diff
}

function Resolve-DeploymentAction {
    param(
        $Existing,
        [Parameter(Mandatory)]$Desired,
        [switch]$RecreateOnSkuChange
    )
    if ($null -eq $Existing) {
        return [pscustomobject]@{ Action = 'create'; Diff = @() }
    }
    $diff = @(Get-DeploymentDiff -Existing $Existing -Desired $Desired)
    if ($diff.Count -eq 0) {
        return [pscustomobject]@{ Action = 'ok'; Diff = @() }
    }
    if ($RecreateOnSkuChange -and $diff.Count -eq 1 -and $diff[0] -eq 'sku') {
        return [pscustomobject]@{ Action = 'recreate'; Diff = $diff }
    }
    return [pscustomobject]@{ Action = 'differs'; Diff = $diff }
}

function New-DeploymentBody {
    param(
        [Parameter(Mandatory)][string]$Sku,
        [Parameter(Mandatory)][int]$Capacity,
        [Parameter(Mandatory)][string]$Model,
        [Parameter(Mandatory)][string]$Version,
        [string]$RaiPolicyName,
        [string]$VersionUpgradeOption
    )
    $properties = @{ model = @{ format = 'OpenAI'; name = $Model; version = $Version } }
    if ($RaiPolicyName) { $properties.raiPolicyName = $RaiPolicyName }
    if ($VersionUpgradeOption) { $properties.versionUpgradeOption = $VersionUpgradeOption }
    return @{
        sku        = @{ name = $Sku; capacity = $Capacity }
        properties = $properties
    }
}

function Resolve-RecreateOutcome {
    # Decide la accion final de un recreate. Solo un PUT nuevo en 'failed'
    # (rechazado o provisioningState fallido) pide vuelta atras: con 'timeout'
    # el deployment nuevo puede seguir creandose y un PUT encima con otro SKU
    # no procede. Si la restauracion no termina en 'succeeded', la cuenta se
    # ha quedado sin el deployment: rollback-failed.
    param(
        [Parameter(Mandatory)][string]$PutResult,
        [string]$RollbackResult
    )
    switch ($PutResult) {
        'succeeded' { return [pscustomobject]@{ Action = 'recreated'; Rollback = $false } }
        'timeout'   { return [pscustomobject]@{ Action = 'timeout'; Rollback = $false } }
    }
    if (-not $RollbackResult) { return [pscustomobject]@{ Action = 'failed'; Rollback = $true } }
    if ($RollbackResult -eq 'succeeded') { return [pscustomobject]@{ Action = 'rolled-back'; Rollback = $true } }
    return [pscustomobject]@{ Action = 'rollback-failed'; Rollback = $true }
}

function Wait-DeploymentDeleted {
    # Sondea el GET del deployment hasta que devuelve 404 (borrado) o vence el
    # plazo. -Get recibe (url, token) y devuelve un objeto con Status; por
    # defecto usa Invoke-Arm del script que carga esta libreria.
    param(
        [Parameter(Mandatory)][string]$Url,
        [Parameter(Mandatory)][string]$Token,
        [Parameter(Mandatory)][datetime]$Deadline,
        [int]$PollSeconds = 5,
        [scriptblock]$Get = { param($u, $t) Invoke-Arm -Method GET -Url $u -Token $t }
    )
    while ($true) {
        $r = & $Get $Url $Token
        if ([int]$r.Status -eq 404) { return $true }
        if ((Get-Date) -gt $Deadline) { return $false }
        if ($PollSeconds -gt 0) { Start-Sleep -Seconds $PollSeconds }
    }
}
