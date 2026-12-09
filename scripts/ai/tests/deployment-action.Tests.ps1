<#
  Tests de scripts/ai/lib/deployment-action.ps1 (decision por deployment de
  apply-deployments.ps1: create, ok, differs o recreate).

  Fija que `recreate` solo sale con -RecreateOnSkuChange y cuando la unica
  diferencia entre el deployment existente y el declarado es el SKU; con
  cualquier otra diferencia (capacidad, modelo, version) sigue siendo
  `differs` aunque el switch este activo (AB#101630).

  Ejecutar:
    pwsh -NoProfile -Command "Invoke-Pester -Path ./scripts/ai/tests/deployment-action.Tests.ps1 -Output Detailed"
#>

BeforeAll {
    . $PSScriptRoot/../lib/deployment-action.ps1

    function New-Existing {
        param([string]$Sku, [int]$Capacity, [string]$Model = 'gpt-4.1', [string]$Version = '2025-04-14')
        [pscustomobject]@{
            name       = 'gpt-4.1-715420'
            sku        = [pscustomobject]@{ name = $Sku; capacity = $Capacity }
            properties = [pscustomobject]@{
                model             = [pscustomobject]@{ name = $Model; version = $Version }
                provisioningState = 'Succeeded'
            }
        }
    }
}

Describe 'Resolve-DeploymentAction' {
    BeforeAll {
        $script:desired = [pscustomobject]@{ name = 'gpt-4.1-715420'; model = 'gpt-4.1'; version = '2025-04-14'; sku = 'DataZoneStandard'; capacity = 150 }
    }

    It 'sin existente es create' {
        (Resolve-DeploymentAction -Existing $null -Desired $desired).Action | Should -Be 'create'
    }

    It 'identico es ok' {
        (Resolve-DeploymentAction -Existing (New-Existing 'DataZoneStandard' 150) -Desired $desired).Action | Should -Be 'ok'
    }

    It 'solo sku distinto sin switch es differs' {
        $r = Resolve-DeploymentAction -Existing (New-Existing 'GlobalStandard' 150) -Desired $desired
        $r.Action | Should -Be 'differs'
        $r.Diff | Should -Be @('sku')
    }

    It 'solo sku distinto con switch es recreate' {
        (Resolve-DeploymentAction -Existing (New-Existing 'GlobalStandard' 150) -Desired $desired -RecreateOnSkuChange).Action | Should -Be 'recreate'
    }

    It 'sku y capacidad distintos con switch sigue siendo differs' {
        $r = Resolve-DeploymentAction -Existing (New-Existing 'GlobalStandard' 250) -Desired $desired -RecreateOnSkuChange
        $r.Action | Should -Be 'differs'
        $r.Diff | Should -Be @('sku', 'capacity')
    }

    It 'sku y modelo distintos con switch sigue siendo differs' {
        (Resolve-DeploymentAction -Existing (New-Existing 'GlobalStandard' 150 'gpt-4o') -Desired $desired -RecreateOnSkuChange).Action | Should -Be 'differs'
    }
}

Describe 'New-DeploymentBody' {
    It 'construye el cuerpo ARM con el sku y la capacidad pedidos' {
        $b = New-DeploymentBody -Sku 'GlobalStandard' -Capacity 150 -Model 'gpt-4.1' -Version '2025-04-14'
        $b.sku.name | Should -Be 'GlobalStandard'
        $b.sku.capacity | Should -Be 150
        $b.properties.model.format | Should -Be 'OpenAI'
        $b.properties.model.name | Should -Be 'gpt-4.1'
        $b.properties.model.version | Should -Be '2025-04-14'
    }
}

Describe 'Wait-DeploymentDeleted' {
    It 'devuelve true cuando el GET pasa a 404 antes del plazo' {
        $script:calls = 0
        $get = {
            param($u, $t)
            $script:calls++
            [pscustomobject]@{ Status = $(if ($script:calls -lt 3) { 200 } else { 404 }) }
        }
        Wait-DeploymentDeleted -Url 'u' -Token 't' -Deadline (Get-Date).AddSeconds(30) -PollSeconds 0 -Get $get | Should -BeTrue
        $script:calls | Should -Be 3
    }

    It 'devuelve false si el plazo vence con el deployment aun presente' {
        $get = { param($u, $t) [pscustomobject]@{ Status = 200 } }
        Wait-DeploymentDeleted -Url 'u' -Token 't' -Deadline (Get-Date).AddSeconds(-1) -PollSeconds 0 -Get $get | Should -BeFalse
    }
}

Describe 'New-DeploymentBody con propiedades del deployment anterior' {
    It 'copia raiPolicyName y versionUpgradeOption cuando se pasan' {
        $b = New-DeploymentBody -Sku 'DataZoneStandard' -Capacity 150 -Model 'text-embedding-3-large' -Version '1' -RaiPolicyName 'Microsoft.DefaultV2' -VersionUpgradeOption 'NoAutoUpgrade'
        $b.properties.raiPolicyName | Should -Be 'Microsoft.DefaultV2'
        $b.properties.versionUpgradeOption | Should -Be 'NoAutoUpgrade'
    }
    It 'no incluye esas claves cuando no se pasan' {
        $b = New-DeploymentBody -Sku 'DataZoneStandard' -Capacity 150 -Model 'gpt-4.1' -Version '2025-04-14'
        $b.properties.ContainsKey('raiPolicyName') | Should -BeFalse
        $b.properties.ContainsKey('versionUpgradeOption') | Should -BeFalse
    }
}

Describe 'Resolve-RecreateOutcome' {
    It 'PUT nuevo succeeded es recreated y no pide vuelta atras' {
        $r = Resolve-RecreateOutcome -PutResult 'succeeded'
        $r.Action | Should -Be 'recreated'
        $r.Rollback | Should -BeFalse
    }
    It 'PUT nuevo timeout es timeout y no pide vuelta atras' {
        $r = Resolve-RecreateOutcome -PutResult 'timeout'
        $r.Action | Should -Be 'timeout'
        $r.Rollback | Should -BeFalse
    }
    It 'PUT nuevo failed pide vuelta atras' {
        $r = Resolve-RecreateOutcome -PutResult 'failed'
        $r.Rollback | Should -BeTrue
    }
    It 'failed con restauracion succeeded es rolled-back' {
        (Resolve-RecreateOutcome -PutResult 'failed' -RollbackResult 'succeeded').Action | Should -Be 'rolled-back'
    }
    It 'failed con restauracion failed es rollback-failed' {
        (Resolve-RecreateOutcome -PutResult 'failed' -RollbackResult 'failed').Action | Should -Be 'rollback-failed'
    }
    It 'failed con restauracion timeout es rollback-failed' {
        (Resolve-RecreateOutcome -PutResult 'failed' -RollbackResult 'timeout').Action | Should -Be 'rollback-failed'
    }
}
