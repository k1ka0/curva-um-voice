# Instalador do Curva Um Voice (por usuario, sem admin):
# 1) publica o app (Release, win-x64, framework-dependent) se ainda nao houver dist\CurvaUmVoice
# 2) copia para %LOCALAPPDATA%\Programs\CurvaUmVoice
# 3) cria atalhos (Desktop e Menu Iniciar) e a entrada em "Aplicativos instalados"
param(
    [switch]$SemPublicar,
    [string]$Origem = ""
)

$ErrorActionPreference = "Stop"
$produto = "Curva Um Voice"
$versao = "1.0.0"
$raiz = Split-Path -Parent $PSScriptRoot
if (-not $Origem) { $Origem = Join-Path $raiz "dist\CurvaUmVoice" }
$destino = Join-Path $env:LOCALAPPDATA "Programs\CurvaUmVoice"
$exe = Join-Path $destino "CurvaUmVoice.exe"

Write-Host "== $produto $versao ? instalacao por usuario =="

if (-not $SemPublicar -and -not (Test-Path (Join-Path $Origem "CurvaUmVoice.exe"))) {
    Write-Host "Publicando (Release, win-x64)... isso pode levar um minuto."
    Push-Location $raiz
    dotnet publish "src\iRacingAssist.Desktop\iRacingAssist.Desktop.csproj" -c Release -r win-x64 --self-contained false -o $Origem | Out-Host
    $code = $LASTEXITCODE
    Pop-Location
    if ($code -ne 0) { Write-Host "Falha na publicacao."; exit 1 }
}

if (-not (Test-Path (Join-Path $Origem "CurvaUmVoice.exe"))) {
    Write-Host "Nao encontrei CurvaUmVoice.exe em $Origem"
    exit 1
}

Get-Process CurvaUmVoice -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 800

if (Test-Path $destino) { Remove-Item $destino -Recurse -Force }
New-Item -ItemType Directory -Path $destino -Force | Out-Null
Copy-Item (Join-Path $Origem "*") $destino -Recurse -Force
Copy-Item (Join-Path $PSScriptRoot "Desinstalar.ps1") $destino -Force
Copy-Item (Join-Path $PSScriptRoot "Desinstalar.bat") $destino -Force

# atalhos
$shell = New-Object -ComObject WScript.Shell
function Novo-Atalho([string]$caminho, [string]$argumentos) {
    $atalho = $shell.CreateShortcut($caminho)
    $atalho.TargetPath = $exe
    $atalho.Arguments = $argumentos
    $atalho.WorkingDirectory = $destino
    $atalho.IconLocation = "$exe,0"
    $atalho.Description = "Curva Um Voice - engenheiro de corrida local por voz"
    $atalho.Save()
}

$desktop = [Environment]::GetFolderPath("Desktop")
$programs = [Environment]::GetFolderPath("Programs")
$startMenu = Join-Path $programs "Curva Um Voice"
New-Item -ItemType Directory -Path $startMenu -Force | Out-Null
Novo-Atalho (Join-Path $desktop "Curva Um Voice.lnk") ""
Novo-Atalho (Join-Path $startMenu "Curva Um Voice.lnk") ""
Novo-Atalho (Join-Path $startMenu "Curva Um Voice (demonstracao).lnk") "--demo"

# entrada em "Aplicativos instalados" (HKCU, sem admin)
$reg = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\CurvaUmVoice"
if (Test-Path $reg) { Remove-Item $reg -Recurse -Force }
New-Item $reg -Force | Out-Null
Set-ItemProperty $reg DisplayName $produto
Set-ItemProperty $reg DisplayVersion $versao
Set-ItemProperty $reg Publisher $produto
Set-ItemProperty $reg InstallLocation $destino
Set-ItemProperty $reg DisplayIcon "$exe,0"
Set-ItemProperty $reg UninstallString "`"$destino\Desinstalar.bat`""
Set-ItemProperty $reg NoModify 1 -Type DWord
Set-ItemProperty $reg NoRepair 1 -Type DWord

Write-Host ""
Write-Host "Instalado em: $destino"
Write-Host "Atalhos: Desktop e Menu Iniciar > Curva Um Voice"
Write-Host "Dados e configuracao: $env:LOCALAPPDATA\CurvaUmVoice"
Write-Host "Para remover: Menu Iniciar > Aplicativos instalados > Curva Um Voice > Desinstalar"
