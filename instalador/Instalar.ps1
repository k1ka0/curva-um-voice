# Instalador do Curva Um Voice (por usuario, sem admin):
# 1) publica o app (Release, win-x64, framework-dependent) se ainda nao houver dist\CurvaUmVoice
# 2) baixa e instala o .NET 10 Desktop Runtime se faltar (Dependencias.ps1; pede UAC uma vez)
# 3) copia para %LOCALAPPDATA%\Programs\CurvaUmVoice
# 4) cria atalhos (Desktop e Menu Iniciar) e a entrada em "Aplicativos instalados"
# 5) opcional: pergunta se baixa o modelo do Whisper (190 MB) e a voz neural Piper Faber (64 MB)
#    -SemDependencias: nao baixa/instala nada de dependencia (instala so o app)
#    -ComExtras: baixa Whisper e Piper sem perguntar (instalacao silenciosa)
param(
    [switch]$SemPublicar,
    [switch]$SemDependencias,
    [switch]$ComExtras,
    [string]$Origem = ""
)

$ErrorActionPreference = "Stop"
$produto = "Curva Um Voice"
$versao = "2.6.0"
$raiz = Split-Path -Parent $PSScriptRoot
$pacote = Join-Path $PSScriptRoot "app"
if (-not $Origem) {
    if (Test-Path (Join-Path $pacote "CurvaUmVoice.exe")) { $Origem = $pacote }
    else { $Origem = Join-Path $raiz "dist\CurvaUmVoice" }
}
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
    Write-Host "Se voce recebeu um ZIP, extraia a pasta inteira antes de rodar o Instalar.bat."
    exit 1
}

# O app publicado precisa do .NET 10 Desktop Runtime na maquina que vai rodar.
$dependencias = Join-Path $PSScriptRoot "Dependencias.ps1"
$temDependencias = Test-Path $dependencias
if ($temDependencias) { . $dependencias }

$temRuntime = $false
if ($temDependencias) {
    $temRuntime = Test-DotNetDesktop10
} else {
    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($dotnet) {
        $runtimes = & dotnet --list-runtimes 2>$null
        if ($runtimes -match "Microsoft\.WindowsDesktop\.App\s+10\.") { $temRuntime = $true }
    }
    if (-not $temRuntime) {
        $shared = Join-Path $env:ProgramFiles "dotnet\shared\Microsoft.WindowsDesktop.App"
        if (Test-Path $shared) {
            if (Get-ChildItem $shared -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -like "10.*" }) { $temRuntime = $true }
        }
    }
}

if (-not $temRuntime -and -not $SemDependencias -and $temDependencias) {
    Write-Host ""
    Write-Host "O .NET 10 Desktop Runtime nao foi encontrado; vou baixar e instalar o oficial da Microsoft (gratuito, ~57 MB)."
    $temRuntime = Instalar-RuntimeDotNet
}

if (-not $temRuntime) {
    Write-Host ""
    Write-Host "ATENCAO: o .NET 10 Desktop Runtime nao foi encontrado nesta maquina."
    if ($SemDependencias) { Write-Host "Voce pediu -SemDependencias, entao nao baixei. Instale manualmente ou rode o Instalar.bat sem esse parametro." }
    Write-Host "Baixe e instale (gratuito, ~55 MB): https://dotnet.microsoft.com/download/dotnet/10.0  (procure '.NET Desktop Runtime 10')"
    Write-Host "Depois rode o Instalar.bat de novo."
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

# Dependencias opcionais (Whisper e voz neural Piper): perguntar se quiser baixar agora.
if (-not $SemDependencias -and $temDependencias) {
    Write-Host ""
    Write-Host "Dependencias opcionais (tudo pode ser baixado depois pelo proprio app):"
    if ($ComExtras -or (Ler-SimNao "Baixar o modelo de reconhecimento de voz Whisper (190 MB)? [S/n]")) {
        Instalar-ModeloWhisper | Out-Null
    }
    if ($ComExtras -or (Ler-SimNao "Baixar a voz neural pt-BR Faber (Piper, 64 MB)? [S/n]")) {
        Instalar-VozPiper -Voz "faber" | Out-Null
    }
    Write-Host "Pronto. A voz neural tambem pode ser baixada em Configuracao > Voz neural (Piper)."
}
