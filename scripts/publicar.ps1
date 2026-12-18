<#
.SYNOPSIS
    Gera a distribuição do LabelStudio e do StockManager na pasta "artifacts": os dois executáveis na mesma pasta, pacote ZIP,
    instalador MSI e somas de verificação.
.PARAMETER Versao
    Versão a gerar, como 1.2.0. Sem ela vale a versão de Directory.Build.props.
.PARAMETER SemTestes
    Não executa os testes antes de publicar.
.PARAMETER SemInstalador
    Gera somente o executável e o ZIP.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1 -Versao 1.1.0 -SemTestes
#>
[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Versao,
    [switch]$SemTestes,
    [switch]$SemInstalador
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$output = Join-Path $root 'artifacts'
$program = Join-Path $output 'LabelStudio'

function Invoke-DotNet {
    param([Parameter(Mandatory)][string]$Description, [Parameter(Mandatory)][string[]]$Arguments)
    Write-Host "==> $Description" -ForegroundColor Cyan
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Falha em: $Description (código $LASTEXITCODE)."
    }
}

Push-Location $root
try {
    if (-not $Versao) {
        $Versao = ([xml](Get-Content -Raw -Encoding UTF8 'Directory.Build.props')).SelectSingleNode('//Version').InnerText
    }

    if (Test-Path $output) {
        Remove-Item -Recurse -Force $output
    }

    New-Item -ItemType Directory -Path $output | Out-Null

    if (-not $SemTestes) {
        foreach ($suite in 'LabelStudio.UnitTests', 'StockManager.UnitTests', 'LabelStudio.IntegrationTests', 'StockManager.IntegrationTests') {
            Invoke-DotNet "Testes: $suite" @('test', '--project', "tests/$suite", '-c', 'Release')
        }
    }

    # Os dois na mesma pasta: o StockManager chama o LabelStudio que estiver ao seu lado, e vice-versa.
    foreach ($app in 'LabelStudio', 'StockManager') {
        Invoke-DotNet "Publicação do $app $Versao" @(
            'publish', "src/$app.Desktop", '-p:PublishProfile=win-x64', "-p:Version=$Versao", '-o', $program, '--nologo')
    }

    Copy-Item 'installer/LEIA-ME.txt' $program

    Write-Host '==> Pacote ZIP' -ForegroundColor Cyan
    $zip = Join-Path $output "LabelStudio-$Versao-win-x64.zip"
    Compress-Archive -Path $program -DestinationPath $zip -CompressionLevel Optimal

    if (-not $SemInstalador) {
        $build = Join-Path $output 'instalador'
        Invoke-DotNet 'Instalador' @(
            'build', 'installer/LabelStudio.Installer.wixproj', '-c', 'Release', "-p:PublishDir=$program", '-o', $build, '--nologo')
        Get-ChildItem -Path $build -Recurse -Filter 'LabelStudio.msi' | Select-Object -First 1 |
            Copy-Item -Destination (Join-Path $output "LabelStudio-$Versao-win-x64.msi")
        Remove-Item -Recurse -Force $build
    }

    Get-ChildItem -Path $output -File | Get-FileHash -Algorithm SHA256 |
        ForEach-Object { "$($_.Hash.ToLowerInvariant())  $(Split-Path -Leaf $_.Path)" } |
        Set-Content -Encoding ASCII (Join-Path $output 'SHA256SUMS.txt')

    Write-Host "Pronto. Arquivos em $output" -ForegroundColor Green
    Get-ChildItem -Path $output -File | ForEach-Object { '{0,-40} {1,8:N1} MB' -f $_.Name, ($_.Length / 1MB) }
}
finally {
    Pop-Location
}
