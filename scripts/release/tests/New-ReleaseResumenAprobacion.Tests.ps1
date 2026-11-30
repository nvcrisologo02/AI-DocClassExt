<#
  Tests de scripts/release/New-ReleaseResumenAprobacion.ps1 (resumen para las aprobaciones).

  Usa un repo de prueba en $TestDrive (copia de releases/ con ficheros stub): no toca red ni BD.

  Ejecutar:
    pwsh -NoProfile -Command "Import-Module Pester -RequiredVersion 5.9.0; Invoke-Pester -Path ./scripts/release/tests/New-ReleaseResumenAprobacion.Tests.ps1 -Output Detailed"
#>

BeforeAll {
    $script:sut = Join-Path $PSScriptRoot '..' 'New-ReleaseResumenAprobacion.ps1'
    $script:repo = (Resolve-Path (Join-Path $PSScriptRoot '..' '..' '..')).Path

    function New-TestFile([string]$Root, [string]$Rel, [string]$Content) {
        $p = Join-Path $Root $Rel
        New-Item -ItemType Directory -Force -Path (Split-Path $p) | Out-Null
        [System.IO.File]::WriteAllText($p, $Content)
    }

    function New-Fixtures([string]$Nombre) {
        $root = Join-Path $TestDrive $Nombre
        $stubPs1 = 'param([string]$Environment, [switch]$DryRun)'
        New-TestFile $root 'scripts/migrations/gpt56-luna/aplicar-luna.ps1' $stubPs1
        New-TestFile $root 'scripts/storage/copy-embeddings-artifacts.ps1' $stubPs1
        New-TestFile $root 'scripts/migrations/clasificador-embeddings/07-modeloconfig-embeddings-modo-version.sql' 'SELECT 1;'
        New-TestFile $root 'releases/_ensayo/ensayo-dev.sql' 'SELECT 1;'
        New-TestFile $root 'releases/_ensayo/ensayo-dev.ps1' $stubPs1
        New-TestFile $root 'releases/CURRENT' "v1.2.0`n"
        New-Item -ItemType Directory -Force -Path (Join-Path $root 'releases/v1.2.0') | Out-Null
        Copy-Item (Join-Path $script:repo 'releases/v1.2.0/release.json') (Join-Path $root 'releases/v1.2.0/release.json') -Force
        Copy-Item (Join-Path $script:repo 'releases/_ensayo/release.json') (Join-Path $root 'releases/_ensayo/release.json') -Force
        return $root
    }

    function Invoke-Sut([string]$Root, [string]$Env, [int]$Max = 2000, [switch]$UnaLinea) {
        return (& $script:sut -Environment $Env -RepoRoot $Root -MaxCaracteres $Max -UnaLinea:$UnaLinea | Out-String).TrimEnd()
    }

    $script:conCambios = New-Fixtures 'con-cambios'
    New-TestFile $script:conCambios 'releases/v1.2.0/cambios.md' "# Cambios`n`n- Primer cambio de negocio`n- Segundo cambio de negocio`n"
    $script:sinCambios = New-Fixtures 'sin-cambios'
}

Describe 'New-ReleaseResumenAprobacion' {
    It 'pre lista las vinetas y solo los pasos de pre con el marcador de entorno sustituido' {
        $t = Invoke-Sut $script:conCambios 'pre'
        $t | Should -Match '(?m)^Que se despliega \(v1\.2\.0 a pre\):$'
        $t | Should -Match '(?m)^- Primer cambio de negocio$'
        $t | Should -Match '(?m)^- Segundo cambio de negocio$'
        $t | Should -Match '(?m)^Pasos de configuracion del manifiesto en pre:$'
        $t | Should -Match '(?m)^- ps1 scripts/migrations/gpt56-luna/aplicar-luna\.ps1 -Environment pre$'
        $t | Should -Match '(?m)^- sql scripts/migrations/clasificador-embeddings/07-modeloconfig-embeddings-modo-version\.sql \(plantilla embeddings\)$'
        $t | Should -Match '(?m)^Embeddings: v5, modo hibrido, restringido hibrido$'
        $t | Should -Match '-SourceEnvironment dev'
        $t | Should -Not -Match '-SourceEnvironment pre'
        $t | Should -Not -Match '<env>'
    }

    It 'prod lista el paso de copia desde pre' {
        $t = Invoke-Sut $script:conCambios 'prod'
        $t | Should -Match '-TargetEnvironment prod -SourceEnvironment pre'
        $t | Should -Not -Match '-SourceEnvironment dev'
    }

    It 'pre sin cambios.md lanza excepcion' {
        { & $script:sut -Environment pre -RepoRoot $script:sinCambios } | Should -Throw '*cambios.md*'
    }

    It 'prod sin cambios.md lanza excepcion' {
        { & $script:sut -Environment prod -RepoRoot $script:sinCambios } | Should -Throw '*cambios.md*'
    }

    It 'pre con cambios.md sin vinetas validas lanza excepcion' {
        $root = New-Fixtures 'sin-vinetas'
        New-TestFile $root 'releases/v1.2.0/cambios.md' "# Solo titulo`n`n* asterisco`n-sin espacio`n"
        { & $script:sut -Environment pre -RepoRoot $root } | Should -Throw '*cambios.md*'
    }

    It 'dev sin cambios.md dice sin resumen de cambios' {
        $t = Invoke-Sut $script:sinCambios 'dev'
        $t | Should -Match '(?m)^Que se despliega \(_ensayo a dev\):$'
        $t | Should -Match '(?m)^- sin resumen de cambios$'
        $t | Should -Match '(?m)^- ps1 releases/_ensayo/ensayo-dev\.ps1 -Environment dev$'
        $t | Should -Match '(?m)^- sql releases/_ensayo/ensayo-dev\.sql$'
        $t | Should -Not -Match 'Embeddings:'
    }

    It 'ignora BOM, CRLF y lineas que no son vinetas' {
        $root = New-Fixtures 'bom-crlf'
        $p = Join-Path $root 'releases/v1.2.0/cambios.md'
        [System.IO.File]::WriteAllText($p, "# Titulo`r`n`r`nTexto suelto`r`n- Cambio A`r`n  - Sub sin contar`r`n- Cambio B`r`n", [System.Text.UTF8Encoding]::new($true))
        $t = Invoke-Sut $root 'pre'
        $t | Should -Not -Match "`r"
        $t | Should -Not -Match [char]0xFEFF
        $t | Should -Not -Match 'Titulo|Texto suelto|Sub sin contar'
        $t | Should -Match '(?m)^- Cambio A$'
        $t | Should -Match '(?m)^- Cambio B$'
    }

    It 'conserva tildes de cambios.md' {
        $root = New-Fixtures 'tildes'
        $p = Join-Path $root 'releases/v1.2.0/cambios.md'
        [System.IO.File]::WriteAllText($p, "- Clasificaci$([char]0xF3)n m$([char]0xE1)s fiable`n", [System.Text.UTF8Encoding]::new($false))
        $t = Invoke-Sut $root 'pre'
        $t | Should -Match "Clasificaci$([char]0xF3)n m$([char]0xE1)s fiable"
    }

    It 'entorno sin pasos dice ninguno' {
        $root = New-Fixtures 'sin-pasos'
        New-TestFile $root 'releases/v1.2.0/release.json' '{ "version": "v1.2.0", "pasos": [ { "tipo": "ps1", "ruta": "scripts/migrations/gpt56-luna/aplicar-luna.ps1", "argumentos": "-Environment <env>", "entornos": ["prod"] } ] }'
        New-TestFile $root 'releases/v1.2.0/cambios.md' "- Cambio`n"
        $t = Invoke-Sut $root 'pre'
        $t | Should -Match '(?m)^Pasos de configuracion del manifiesto en pre:\r?\n- ninguno$'
    }

    It 'recorta vinetas enteras al superar el tope y remite a docs/releases' {
        $root = New-Fixtures 'tope'
        $vinetas = 1..20 | ForEach-Object { "- Cambio numero $_ " + ('x' * 60) }
        New-TestFile $root 'releases/v1.2.0/cambios.md' (($vinetas -join "`n") + "`n")
        $t = Invoke-Sut $root 'pre' -Max 800
        $t.Length | Should -BeLessOrEqual 800
        $t | Should -Match '\(lista completa en docs/releases/v1\.2\.0/release\.md\)'
        $t | Should -Match '(?m)^- Cambio numero 1 x{60}$'
        $t | Should -Not -Match 'Cambio numero 20 '
        foreach ($l in ($t -split "`n" | Where-Object { $_ -like '- Cambio numero*' })) { $l | Should -Match 'x{60}$' }
        $t | Should -Match 'aplicar-luna\.ps1 -Environment pre'
    }

    It 'sin recorte no anade la remision' {
        $t = Invoke-Sut $script:conCambios 'pre'
        $t | Should -Not -Match 'lista completa'
    }

    It 'UnaLinea no contiene saltos' {
        $t = Invoke-Sut $script:conCambios 'pre' -UnaLinea
        $t | Should -Not -Match "[`r`n]"
        $t | Should -Match 'Que se despliega \(v1\.2\.0 a pre\): \| - Primer cambio de negocio \| '
    }
}
