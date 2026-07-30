#Requires -Version 5.1
<#
.SYNOPSIS
  Ajuda a instalar e configurar o GitHub Actions self-hosted runner
  para deploy do Fincheck no Docker Desktop local.

.DESCRIPTION
  1. Garante Docker Desktop acessível
  2. Descarrega o runner (Windows x64)
  3. Configura com labels: docker-desktop
  4. Opcionalmente inicia o runner em foreground (recomendado com Docker Desktop)

.NOTES
  Obtém o token em:
  https://github.com/vitorcastro78/Fincheck/settings/actions/runners/new
  (Settings → Actions → Runners → New self-hosted runner → Windows)

.EXAMPLE
  .\scripts\setup-github-runner.ps1 -Token "AAAA..."
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$Token,

    [string]$RepoUrl = "https://github.com/vitorcastro78/Fincheck",

    [string]$RunnerDir = "$env:USERPROFILE\actions-runner-fincheck",

    [string]$RunnerName = "$env:COMPUTERNAME-docker-desktop",

    [switch]$Start
)

$ErrorActionPreference = "Stop"

Write-Host "==> A verificar Docker Desktop..." -ForegroundColor Cyan
docker version | Out-Null
docker compose version | Out-Null
Write-Host "    Docker OK." -ForegroundColor Green

if (-not (Test-Path $RunnerDir)) {
    New-Item -ItemType Directory -Path $RunnerDir | Out-Null
}

Set-Location $RunnerDir

if (-not (Test-Path ".\config.cmd")) {
    Write-Host "==> A descarregar GitHub Actions runner..." -ForegroundColor Cyan
    $api = "https://api.github.com/repos/actions/runner/releases/latest"
    $release = Invoke-RestMethod -Uri $api -Headers @{ "User-Agent" = "Fincheck-setup" }
    $asset = $release.assets | Where-Object { $_.name -match 'actions-runner-win-x64-.*\.zip$' } | Select-Object -First 1
    if (-not $asset) { throw "Nao foi encontrado o ZIP win-x64 do runner." }

    $zip = Join-Path $RunnerDir $asset.name
    Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $zip
    Expand-Archive -Path $zip -DestinationPath $RunnerDir -Force
    Remove-Item $zip -Force
    Write-Host "    Runner $($release.tag_name) instalado em $RunnerDir" -ForegroundColor Green
}
else {
    Write-Host "==> Runner ja existe em $RunnerDir" -ForegroundColor Yellow
}

if (-not (Test-Path ".\.runner")) {
    Write-Host "==> A configurar runner ($RunnerName)..." -ForegroundColor Cyan
    # --labels adiciona docker-desktop aos labels default (self-hosted, Windows, X64)
    & .\config.cmd --url $RepoUrl --token $Token --name $RunnerName --labels docker-desktop --work "_work" --unattended --replace
    if ($LASTEXITCODE -ne 0) { throw "config.cmd falhou com codigo $LASTEXITCODE" }
    Write-Host "    Configurado." -ForegroundColor Green
}
else {
    Write-Host "==> Runner ja configurado (.runner presente). Para reconfigurar, apaga a pasta e volta a correr." -ForegroundColor Yellow
}

Write-Host ""
Write-Host "IMPORTANTE com Docker Desktop:" -ForegroundColor Yellow
Write-Host "  Corre o runner em sessao de utilizador (nao como servico Local System),"
Write-Host "  senao o Docker Desktop pode nao estar acessivel."
Write-Host ""
Write-Host "  Arranque manual:" -ForegroundColor Cyan
Write-Host "    cd $RunnerDir"
Write-Host "    .\run.cmd"
Write-Host ""
Write-Host "  Ou volta a correr este script com -Start" -ForegroundColor Cyan
Write-Host ""

if ($Start) {
    Write-Host "==> A iniciar runner (Ctrl+C para parar)..." -ForegroundColor Cyan
    & .\run.cmd
}
