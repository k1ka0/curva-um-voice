# Desinstala o Curva Um Voice: atalhos, entrada em Aplicativos instalados e a pasta do aplicativo.
# Os dados do usuario (%LOCALAPPDATA%\CurvaUmVoice) sao mantidos.
$ErrorActionPreference = "SilentlyContinue"

$destino = Split-Path -Parent $PSCommandPath
if (-not (Test-Path (Join-Path $destino "CurvaUmVoice.exe"))) {
    $destino = Join-Path $env:LOCALAPPDATA "Programs\CurvaUmVoice"
}

Get-Process CurvaUmVoice | Stop-Process -Force
Start-Sleep -Milliseconds 800

$desktop = [Environment]::GetFolderPath("Desktop")
$startMenu = Join-Path ([Environment]::GetFolderPath("Programs")) "Curva Um Voice"

Remove-Item (Join-Path $desktop "Curva Um Voice.lnk") -Force
Remove-Item $startMenu -Recurse -Force
Remove-Item "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\CurvaUmVoice" -Recurse -Force
if (Test-Path $destino) { Remove-Item $destino -Recurse -Force }

Write-Host ""
Write-Host "Curva Um Voice desinstalado."
Write-Host "Seus dados (configuracao, historico, modelo) continuam em $env:LOCALAPPDATA\CurvaUmVoice"
