# Dependencias do Curva Um Voice: runtime .NET 10 Desktop, modelo do Whisper (opcional) e voz Piper (opcional).
# Dot-sourced por Instalar.ps1; tambem pode ser testado sozinho:
#   powershell -NoProfile -Command ". .\instalador\Dependencias.ps1; Instalar-RuntimeDotNet -SemInstalar"

function Test-DotNetDesktop10 {
    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($dotnet) {
        $runtimes = & dotnet --list-runtimes 2>$null
        if ($runtimes -match "Microsoft\.WindowsDesktop\.App\s+10\.") { return $true }
    }
    $shared = Join-Path $env:ProgramFiles "dotnet\shared\Microsoft.WindowsDesktop.App"
    if (Test-Path $shared) {
        if (Get-ChildItem $shared -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -like "10.*" }) { return $true }
    }
    return $false
}

function Convert-HexParaBase64([string]$hex) {
    $bytes = New-Object byte[] ($hex.Length / 2)
    for ($i = 0; $i -lt $bytes.Length; $i++) { $bytes[$i] = [Convert]::ToByte($hex.Substring($i * 2, 2), 16) }
    return [Convert]::ToBase64String($bytes)
}

function Get-RuntimeDotNetInfo {
    # Manifesto oficial da Microsoft: pega o windowsdesktop-runtime win-x64 mais recente da linha 10.0 (url + sha512).
    $meta = Invoke-RestMethod -Uri "https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json" -TimeoutSec 60
    foreach ($rel in $meta.releases) {
        $wd = $rel.windowsdesktop
        if ($null -eq $wd) { continue }
        $file = $wd.files | Where-Object { $_.name -match '^windowsdesktop-runtime-(?:[0-9.]+-)?win-x64\.exe$' } | Select-Object -First 1
        if ($null -ne $file) { return @{ Url = $file.url; Hash = $file.hash; Version = $wd.version } }
    }
    return $null
}

function Get-Arquivo([string]$url, [string]$destino) {
    # curl.exe (Windows 10 1803+): progresso simples e retomavel; cai para Invoke-WebRequest se faltar.
    $curl = Get-Command curl.exe -ErrorAction SilentlyContinue
    if ($curl) {
        & curl.exe -L --fail --retry 2 -o $destino $url
        if (($LASTEXITCODE -eq 0) -and (Test-Path $destino)) { return $true }
        Remove-Item $destino -Force -ErrorAction SilentlyContinue
        return $false
    }
    try {
        Invoke-WebRequest -Uri $url -OutFile $destino -UseBasicParsing
        return (Test-Path $destino)
    } catch {
        return $false
    }
}

function Instalar-RuntimeDotNet {
    # Baixa o instalador oficial do .NET 10 Desktop Runtime, confere o SHA-512 do manifesto e instala.
    # -SemInstalar: so baixa e confere o checksum (para testar sem instalar nada).
    param([switch]$SemInstalar)
    try { $info = Get-RuntimeDotNetInfo } catch { Write-Host ("Nao consegui consultar o manifesto da Microsoft: " + $_.Exception.Message); return $false }
    if ($null -eq $info) { Write-Host "Nao encontrei o instalador do .NET 10 Desktop Runtime no manifesto da Microsoft."; return $false }
    $tmp = Join-Path $env:TEMP ("windowsdesktop-runtime-{0}-win-x64.exe" -f $info.Version)
    Write-Host ("Baixando o .NET 10 Desktop Runtime {0} (gratuito, ~55 MB)..." -f $info.Version)
    if (-not (Get-Arquivo $info.Url $tmp)) { Write-Host "Falha no download do .NET Desktop Runtime."; return $false }
    if ($info.Hash) {
        # o manifesto pode vir em hex (128 chars) ou base64
        $hex = (Get-FileHash $tmp -Algorithm SHA512).Hash
        $ok = ($hex -ieq $info.Hash) -or ((Convert-HexParaBase64 $hex) -eq $info.Hash)
        if (-not $ok) {
            Write-Host "ATENCAO: o checksum do runtime nao confere com o manifesto da Microsoft; download descartado."
            Remove-Item $tmp -Force -ErrorAction SilentlyContinue
            return $false
        }
    }
    $tam = [math]::Round((Get-Item $tmp).Length / 1MB, 1)
    if ($SemInstalar) { Write-Host ("Runtime baixado e conferido: {0} ({1} MB)" -f $tmp, $tam); return $true }
    Write-Host "Instalando o runtime (o Windows pede permissao de administrador)..."
    $p = Start-Process -FilePath $tmp -ArgumentList "/install", "/passive", "/norestart" -Wait -PassThru
    Remove-Item $tmp -Force -ErrorAction SilentlyContinue
    if ($p.ExitCode -eq 0 -or $p.ExitCode -eq 3010) {
        if (Test-DotNetDesktop10) { Write-Host "Runtime instalado."; return $true }
        Write-Host ("O instalador do runtime terminou (codigo {0}), mas o runtime ainda nao aparece. Se pediu reinicio, reinicie o Windows e rode o Instalar.bat de novo." -f $p.ExitCode)
        return $false
    }
    Write-Host ("O instalador do runtime retornou codigo {0}." -f $p.ExitCode)
    return $false
}

function Test-ModeloWhisper {
    param([string]$ModelosDir = (Join-Path $env:LOCALAPPDATA "CurvaUmVoice\models"))
    $alvo = Join-Path $ModelosDir "ggml-small-q5_1.bin"
    return ((Test-Path $alvo) -and ((Get-Item $alvo).Length -gt 100MB))
}

function Instalar-ModeloWhisper {
    # Opcional: modelo ggml-small-q5_1.bin (190 MB) do whisper.cpp -- sem ele o app usa o reconhecimento do Windows.
    param([string]$ModelosDir = (Join-Path $env:LOCALAPPDATA "CurvaUmVoice\models"))
    if (Test-ModeloWhisper -ModelosDir $ModelosDir) { Write-Host "Modelo do Whisper ja presente."; return $true }
    try { New-Item -ItemType Directory -Path $ModelosDir -Force | Out-Null } catch { }
    $alvo = Join-Path $ModelosDir "ggml-small-q5_1.bin"
    $part = "$alvo.part"
    $url = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q5_1.bin"
    Write-Host "Baixando o modelo do Whisper (190 MB)..."
    if (-not (Get-Arquivo $url $part)) {
        Remove-Item $part -Force -ErrorAction SilentlyContinue
        Write-Host "Falha no download do modelo do Whisper (pode baixar depois; o app usa o reconhecimento do Windows)."
        return $false
    }
    $tam = (Get-Item $part).Length
    if ($tam -lt 100MB) {
        Remove-Item $part -Force -ErrorAction SilentlyContinue
        Write-Host "Download do modelo do Whisper incompleto; descartado."
        return $false
    }
    Move-Item $part $alvo -Force
    Write-Host ("Modelo do Whisper instalado em {0} ({1:N0} MB)" -f $alvo, ($tam / 1MB))
    return $true
}

function Test-VozPiper {
    param([string]$Voz = "faber", [string]$ModelosDir = (Join-Path $env:LOCALAPPDATA "CurvaUmVoice\models"))
    $mapa = Get-MapaPiper
    $v = $mapa[$Voz.ToLower()]
    if ($null -eq $v) { return $false }
    $dir = Join-Path (Join-Path $ModelosDir "tts") $v.Pasta
    return ((Test-Path (Join-Path $dir $v.Modelo)) -and (Test-Path (Join-Path $dir "tokens.txt")) -and (Test-Path (Join-Path $dir "espeak-ng-data")))
}

function Get-MapaPiper {
    return @{
        faber    = @{ Pasta = "vits-piper-pt_BR-faber-medium"; Modelo = "pt_BR-faber-medium.onnx"; Arquivo = "vits-piper-pt_BR-faber-medium.tar.bz2" }
        cadu     = @{ Pasta = "vits-piper-pt_BR-cadu-medium";  Modelo = "pt_BR-cadu-medium.onnx";  Arquivo = "vits-piper-pt_BR-cadu-medium.tar.bz2" }
        jeff     = @{ Pasta = "vits-piper-pt_BR-jeff-medium";  Modelo = "pt_BR-jeff-medium.onnx";  Arquivo = "vits-piper-pt_BR-jeff-medium.tar.bz2" }
        edresson = @{ Pasta = "vits-piper-pt_BR-edresson-low"; Modelo = "pt_BR-edresson-low.onnx"; Arquivo = "vits-piper-pt_BR-edresson-low.tar.bz2" }
    }
}

function Instalar-VozPiper {
    # Opcional: voz neural pt-BR (Piper, ~64 MB) do release oficial do sherpa-onnx.
    param([string]$Voz = "faber", [string]$ModelosDir = (Join-Path $env:LOCALAPPDATA "CurvaUmVoice\models"))
    $mapa = Get-MapaPiper
    $v = $mapa[$Voz.ToLower()]
    if ($null -eq $v) { Write-Host ("Voz Piper desconhecida: {0}" -f $Voz); return $false }
    if (Test-VozPiper -Voz $Voz -ModelosDir $ModelosDir) { Write-Host ("Voz Piper {0} ja instalada." -f $Voz); return $true }
    $tts = Join-Path $ModelosDir "tts"
    try { New-Item -ItemType Directory -Path $tts -Force | Out-Null } catch { }
    $url = "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/" + $v.Arquivo
    $tar = Join-Path $env:TEMP $v.Arquivo
    Write-Host ("Baixando a voz neural {0} (64 MB)..." -f $Voz)
    if (-not (Get-Arquivo $url $tar)) {
        Write-Host "Falha no download da voz Piper (pode baixar depois em Configuracao > Voz)."
        return $false
    }
    # usa SEMPRE o tar.exe do Windows (bsdtar, %SystemRoot%\System32) -- o tar do Git Bash nao entende C:\
    $tarExe = Join-Path $env:SystemRoot "System32\tar.exe"
    if (-not (Test-Path $tarExe)) {
        $cmd = Get-Command tar.exe -ErrorAction SilentlyContinue
        $tarExe = if ($cmd) { $cmd.Source } else { "" }
    }
    if (-not $tarExe) {
        Write-Host "tar.exe nao encontrado (Windows 10 1803+); a voz pode ser baixada depois em Configuracao > Voz."
        Remove-Item $tar -Force -ErrorAction SilentlyContinue
        return $false
    }
    & $tarExe -xjf $tar -C $tts
    $ok = ($LASTEXITCODE -eq 0) -and (Test-VozPiper -Voz $Voz -ModelosDir $ModelosDir)
    Remove-Item $tar -Force -ErrorAction SilentlyContinue
    if ($ok) { Write-Host ("Voz Piper {0} instalada." -f $Voz); return $true }
    Write-Host "Falha ao extrair a voz Piper."
    return $false
}

function Ler-SimNao([string]$pergunta) {
    try {
        if ([Console]::IsInputRedirected) { return $false }
        $r = Read-Host $pergunta
        if ($null -eq $r) { return $false }
        $r = $r.Trim().ToLower()
        if ($r -eq "" -or $r -eq "s" -or $r -eq "sim") { return $true }
        return $false
    } catch {
        return $false
    }
}
