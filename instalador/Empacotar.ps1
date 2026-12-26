# Gera o pacote distribuivel do Curva Um Voice:
#   dist\CurvaUmVoice-<versao>\        pasta pronta (app + Instalar.bat + LEIA-ME)
#   dist\CurvaUmVoice-<versao>.zip      o mesmo, compactado
#   dist\Instalador-CurvaUmVoice-<versao>.exe  SFX do WinRAR (se o WinRAR estiver instalado)
param([switch]$SemPublicar)
$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $root "src\iRacingAssist.Desktop\iRacingAssist.Desktop.csproj"
$ver = ([xml](Get-Content $csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $ver) { $ver = "0.0.0" }
Write-Host "Versao: $ver"

$dist = Join-Path $root "dist"
$app = Join-Path $dist "CurvaUmVoice"
$pkg = Join-Path $dist "CurvaUmVoice-$ver"

if (-not $SemPublicar -or -not (Test-Path (Join-Path $app "CurvaUmVoice.exe"))) {
    Write-Host "Publicando (Release, win-x64)..."
    Push-Location $root
    dotnet publish "src\iRacingAssist.Desktop\iRacingAssist.Desktop.csproj" -c Release -r win-x64 --self-contained false -o $app | Out-Host
    $code = $LASTEXITCODE
    Pop-Location
    if ($code -ne 0) { throw "falha na publicacao" }
}

if (Test-Path $pkg) { Remove-Item $pkg -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $pkg "app") -Force | Out-Null
Copy-Item (Join-Path $app "*") (Join-Path $pkg "app") -Recurse -Force
foreach ($f in "Instalar.bat", "Instalar.ps1", "Dependencias.ps1", "Desinstalar.bat", "Desinstalar.ps1", "LEIA-ME.txt") {
    Copy-Item (Join-Path $PSScriptRoot $f) $pkg -Force
}

$zip = Join-Path $dist "CurvaUmVoice-$ver.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $pkg -DestinationPath $zip
Write-Host ("ZIP:  {0}  ({1:N1} MB)" -f $zip, ((Get-Item $zip).Length / 1MB))

$rar = Join-Path $env:ProgramFiles "WinRAR\WinRAR.exe"
if (Test-Path $rar) {
    $cfg = Join-Path $env:TEMP "curva-sfx.txt"
    @"
;The comment below contains SFX script commands
Setup=Instalar.bat
TempMode
Silent=0
Overwrite=1
Title=Curva Um Voice $ver
"@ | Set-Content $cfg -Encoding ASCII
    $exe = Join-Path $dist "Instalador-CurvaUmVoice-$ver.exe"
    if (Test-Path $exe) { Remove-Item $exe -Force }
    Push-Location $pkg
    & $rar a -r -sfx -ep1 "-z$cfg" $exe "*" | Out-Null
    Pop-Location
    if (Test-Path $exe) {
        Write-Host ("EXE:  {0}  ({1:N1} MB)" -f $exe, ((Get-Item $exe).Length / 1MB))
        $fixo = Join-Path $dist "CurvaUmVoice-Setup.exe"
        Copy-Item $exe $fixo -Force
        Write-Host ("EXE fixo: {0}  (link estavel do GitHub Releases)" -f $fixo)
        $hash = (Get-FileHash $fixo -Algorithm SHA256).Hash.ToLower()
        Write-Host ("SHA-256 (CurvaUmVoice-Setup.exe): {0}" -f $hash)
    }
    else { Write-Host "AVISO: o WinRAR nao gerou o SFX" }
}
else { Write-Host "WinRAR nao encontrado: gerado apenas o ZIP." }

Write-Host ""
Write-Host "Pacote pronto: $pkg"
Write-Host "Para instalar: rode Instalar.bat na pasta (ou o .exe, se gerado)."
