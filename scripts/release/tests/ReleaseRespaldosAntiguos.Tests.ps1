<#
  Tests de Select-ReleaseRespaldoAntiguo (ReleaseCommon.psm1) y de scripts/release/Remove-ReleaseRespaldosAntiguos.ps1.

  Mockean Invoke-ReleaseSql: no tocan ninguna base de datos.

  Ejecutar:
    pwsh -NoProfile -Command "Import-Module Pester -RequiredVersion 5.9.0; Invoke-Pester -Path ./scripts/release/tests/ReleaseRespaldosAntiguos.Tests.ps1 -Output Detailed"
#>

BeforeAll {
    $script:borra = Join-Path $PSScriptRoot '..' 'Remove-ReleaseRespaldosAntiguos.ps1'
    Import-Module (Join-Path $PSScriptRoot '..' 'ReleaseCommon.psm1') -Force -Global

    function T([string]$Nombre, [int]$EdadMinutos) {
        [pscustomobject]@{ Nombre = $Nombre; EdadMinutos = $EdadMinutos }
    }
}

Describe 'Select-ReleaseRespaldoAntiguo' {
    It 'selecciona los cuatro patrones con mas de 7 dias' {
        $r = Select-ReleaseRespaldoAntiguo -BuildId 900 -DiasRetencion 7 -Tablas @(
            (T 'Tipologias' 500000), (T 'ModeloConfigs' 500000),
            (T 'Tipologias__rel_80366' 20000),
            (T 'Tipologias__bak_configseed_build80465' 20000),
            (T 'ModeloConfigs__bak_20261201_101010' 20000),
            (T 'ModeloConfigs__bak_20261201_101010123' 20000))
        @($r).Nombre | Should -Be @('Tipologias__rel_80366', 'Tipologias__bak_configseed_build80465', 'ModeloConfigs__bak_20261201_101010', 'ModeloConfigs__bak_20261201_101010123')
    }
    It 'respeta el limite exacto de antiguedad' {
        # 7 dias = 10080 minutos: 10079 se conserva, 10080 se borra.
        $r = Select-ReleaseRespaldoAntiguo -BuildId 900 -DiasRetencion 7 -Tablas @((T 'Tipologias' 500000), (T 'Tipologias__rel_1' 10079), (T 'Tipologias__rel_2' 10080))
        @($r).Nombre | Should -Be @('Tipologias__rel_2')
    }
    It 'no selecciona las copias del run en curso aunque sean antiguas' {
        $r = Select-ReleaseRespaldoAntiguo -BuildId 900 -DiasRetencion 7 -Tablas @((T 'Tipologias' 500000), (T 'Tipologias__rel_900' 20000), (T 'Tipologias__bak_configseed_build900' 20000), (T 'Tipologias__rel_9000' 20000))
        @($r).Nombre | Should -Be @('Tipologias__rel_9000')
    }
    It 'no selecciona si la tabla base no existe' {
        $r = Select-ReleaseRespaldoAntiguo -BuildId 900 -DiasRetencion 7 -Tablas @((T 'Borrada__rel_5' 20000))
        @($r).Count | Should -Be 0
    }
    It 'no selecciona nombres parecidos' {
        $r = Select-ReleaseRespaldoAntiguo -BuildId 900 -DiasRetencion 7 -Tablas @(
            (T 'Tipologias' 500000), (T 'Documentos' 500000),
            (T 'Tipologias__bak_manual' 20000), (T 'Documentos__rel_abc' 20000), (T 'tipologias__REL_5' 20000),
            (T 'Tipologias__rel_5_old' 20000), (T 'Tipologias__bak_2026120_101010' 20000), (T 'Tipologias_rel_5' 20000))
        @($r).Count | Should -Be 0
    }
    It 'nunca selecciona una tabla base' {
        $r = Select-ReleaseRespaldoAntiguo -BuildId 900 -DiasRetencion 7 -Tablas @((T 'Tipologias' 500000), (T 'Documentos' 500000))
        @($r).Count | Should -Be 0
    }
    It 'copia de una copia: solo si lo anterior al ultimo sufijo existe' {
        $r = Select-ReleaseRespaldoAntiguo -BuildId 900 -DiasRetencion 7 -Tablas @(
            (T 'Tipologias' 500000), (T 'Tipologias__rel_5' 3000), (T 'Tipologias__rel_5__bak_20261201_101010' 20000),
            (T 'Huerfana__rel_5__bak_20261201_101010' 20000))
        @($r).Nombre | Should -Be @('Tipologias__rel_5__bak_20261201_101010')
    }
    It 'sin tablas devuelve vacio' {
        @(Select-ReleaseRespaldoAntiguo -BuildId 900 -DiasRetencion 7 -Tablas @()).Count | Should -Be 0
    }
}

Describe 'Remove-ReleaseRespaldosAntiguos' {
    BeforeAll {
        function F([string]$Nombre, [int]$EdadMinutos, [int]$Filas) {
            [pscustomobject]@{ Nombre = $Nombre; FechaCreacion = [datetime]'2026-12-01T10:10:10'; EdadMinutos = $EdadMinutos; Filas = $Filas }
        }
        # Listado comun: una tabla base, dos copias antiguas y una reciente.
        $global:RespListado = @(
            (F 'Tipologias' 500000 239),
            (F 'Tipologias__rel_1' 20000 213),
            (F 'Tipologias__bak_20261201_101010' 20000 239),
            (F 'Tipologias__rel_2' 3000 239))
    }
    BeforeEach {
        $global:RespOut = Join-Path $TestDrive ([guid]::NewGuid().ToString('N'))
        $global:RespJson = Join-Path $global:RespOut 'respaldos-borrados.json'
    }
    AfterAll { Remove-Variable -Name RespListado, RespOut, RespJson -Scope Global -ErrorAction SilentlyContinue }

    It 'borra solo las antiguas y escribe el JSON' {
        Mock Invoke-ReleaseSql { $global:RespListado } -ParameterFilter { $Query -match 'sys\.tables' }
        Mock Invoke-ReleaseSql { } -ParameterFilter { $Query -match 'DROP TABLE' }
        & $script:borra -Server s -Database d -BuildId 900 -OutDir $global:RespOut 6>&1 | Out-Null
        $LASTEXITCODE | Should -Be 0
        Should -Invoke Invoke-ReleaseSql -Times 2 -Exactly -ParameterFilter { $Query -match 'DROP TABLE' }
        Should -Invoke Invoke-ReleaseSql -Times 1 -Exactly -ParameterFilter { $Query -eq 'SET LOCK_TIMEOUT 30000; DROP TABLE [dbo].[Tipologias__rel_1]' }
        Should -Invoke Invoke-ReleaseSql -Times 1 -Exactly -ParameterFilter { $Query -eq 'SET LOCK_TIMEOUT 30000; DROP TABLE [dbo].[Tipologias__bak_20261201_101010]' }
        Should -Invoke Invoke-ReleaseSql -Times 0 -ParameterFilter { $Query -match 'DROP TABLE' -and $Query -match 'Tipologias__rel_2|\[Tipologias\]' }
        $j = @(Get-Content -LiteralPath $global:RespJson -Raw | ConvertFrom-Json)
        $j.Count | Should -Be 2
        $j.tabla | Should -Be @('Tipologias__rel_1', 'Tipologias__bak_20261201_101010')
        $j.resultado | Should -Be @('borrada', 'borrada')
        $j.filas | Should -Be @(213, 239)
        (Get-Content -LiteralPath $global:RespJson -Raw) | Should -Match '"fechaCreacion":\s*"2026-12-01T10:10:10"'
    }
    It '-Simular no borra' {
        Mock Invoke-ReleaseSql { $global:RespListado } -ParameterFilter { $Query -match 'sys\.tables' }
        Mock Invoke-ReleaseSql { } -ParameterFilter { $Query -match 'DROP TABLE' }
        & $script:borra -Server s -Database d -BuildId 900 -OutDir $global:RespOut -Simular 6>&1 | Out-Null
        $LASTEXITCODE | Should -Be 0
        Should -Invoke Invoke-ReleaseSql -Times 0 -ParameterFilter { $Query -match 'DROP TABLE' }
        $j = @(Get-Content -LiteralPath $global:RespJson -Raw | ConvertFrom-Json)
        $j.resultado | Should -Be @('simulada', 'simulada')
    }
    It 'sin candidatas escribe lista vacia' {
        Mock Invoke-ReleaseSql { , @($global:RespListado[0]) } -ParameterFilter { $Query -match 'sys\.tables' }
        Mock Invoke-ReleaseSql { } -ParameterFilter { $Query -match 'DROP TABLE' }
        & $script:borra -Server s -Database d -BuildId 900 -OutDir $global:RespOut 6>&1 | Out-Null
        $LASTEXITCODE | Should -Be 0
        Should -Invoke Invoke-ReleaseSql -Times 0 -ParameterFilter { $Query -match 'DROP TABLE' }
        ((Get-Content -LiteralPath $global:RespJson -Raw) -replace '\s', '') | Should -Be '[]'
    }
    It 'un DROP que falla no detiene los demas' {
        Mock Invoke-ReleaseSql { $global:RespListado } -ParameterFilter { $Query -match 'sys\.tables' }
        Mock Invoke-ReleaseSql { } -ParameterFilter { $Query -match 'DROP TABLE' }
        Mock Invoke-ReleaseSql { throw 'tabla referenciada por una vista' } -ParameterFilter { $Query -eq 'SET LOCK_TIMEOUT 30000; DROP TABLE [dbo].[Tipologias__rel_1]' }
        & $script:borra -Server s -Database d -BuildId 900 -OutDir $global:RespOut 6>&1 | Out-Null
        $LASTEXITCODE | Should -Be 2
        Should -Invoke Invoke-ReleaseSql -Times 1 -Exactly -ParameterFilter { $Query -eq 'SET LOCK_TIMEOUT 30000; DROP TABLE [dbo].[Tipologias__bak_20261201_101010]' }
        $j = @(Get-Content -LiteralPath $global:RespJson -Raw | ConvertFrom-Json)
        $j.resultado | Should -Be @('error', 'borrada')
        $j[0].error | Should -Match 'referenciada'
    }
    It 'si falla el listado no borra nada' {
        Mock Invoke-ReleaseSql { throw 'sin acceso' } -ParameterFilter { $Query -match 'sys\.tables' }
        Mock Invoke-ReleaseSql { } -ParameterFilter { $Query -match 'DROP TABLE' }
        & $script:borra -Server s -Database d -BuildId 900 -OutDir $global:RespOut 6>&1 | Out-Null
        $LASTEXITCODE | Should -Be 2
        Should -Invoke Invoke-ReleaseSql -Times 0 -ParameterFilter { $Query -match 'DROP TABLE' }
    }
    It 'rechaza DiasRetencion menor que 1' {
        Mock Invoke-ReleaseSql { }
        & $script:borra -Server s -Database d -BuildId 900 -OutDir $global:RespOut -DiasRetencion 0 6>&1 | Out-Null
        $LASTEXITCODE | Should -Be 2
        Should -Invoke Invoke-ReleaseSql -Times 0
    }
    It 'rechaza un BuildId no numerico' {
        Mock Invoke-ReleaseSql { }
        & $script:borra -Server s -Database d -BuildId '7;DROP' -OutDir $global:RespOut 6>&1 | Out-Null
        $LASTEXITCODE | Should -Be 2
        Should -Invoke Invoke-ReleaseSql -Times 0
    }
}
