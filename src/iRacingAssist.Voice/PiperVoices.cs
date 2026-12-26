using System.Diagnostics;
using System.IO;
using iRacingAssist.Core.Config;

namespace iRacingAssist.Voice;

/// <summary>Voz neural pt-BR do Piper (modelo VITS do k2-fsa/sherpa-onnx, licenca MIT).</summary>
public sealed record PiperVoice(string Id, string Label, string Description, string Archive, string Folder, string ModelFile, int SizeMb);

/// <summary>
/// Catalogo das vozes Piper pt-BR usadas com o sherpa-onnx (todas masculinas; o Piper pt_BR
/// nao tem voz feminina). Os arquivos ficam em %LOCALAPPDATA%\CurvaUmVoice\models\tts e sao
/// baixados sob demanda pela tela de Configuracao (nada vem no instalador).
/// </summary>
public static class PiperVoices
{
    public const string DownloadBase = "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/";

    public static IReadOnlyList<PiperVoice> All { get; } = new[]
    {
        new PiperVoice("faber", "Faber", "masculina, Piper medium (boa e natural)", "vits-piper-pt_BR-faber-medium.tar.bz2",
            "vits-piper-pt_BR-faber-medium", "pt_BR-faber-medium.onnx", 64),
        new PiperVoice("cadu", "Cadu", "masculina, Piper medium", "vits-piper-pt_BR-cadu-medium.tar.bz2",
            "vits-piper-pt_BR-cadu-medium", "pt_BR-cadu-medium.onnx", 64),
        new PiperVoice("jeff", "Jeff", "masculina, Piper medium", "vits-piper-pt_BR-jeff-medium.tar.bz2",
            "vits-piper-pt_BR-jeff-medium", "pt_BR-jeff-medium.onnx", 64),
        new PiperVoice("edresson", "Edresson", "masculina, Piper low (mais leve, menos natural)", "vits-piper-pt_BR-edresson-low.tar.bz2",
            "vits-piper-pt_BR-edresson-low", "pt_BR-edresson-low.onnx", 64),
    };

    public static PiperVoice Default => All[0];

    public static PiperVoice Find(string? id) =>
        All.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Default;

    public static string TtsDirectory => Path.Combine(AppPaths.ModelsDirectory, "tts");

    public static bool IsInstalled(PiperVoice voice) => TryFindModelFiles(voice, TtsDirectory, out _, out _, out _);

    public static bool TryFindModelFiles(PiperVoice voice, out string model, out string tokens, out string dataDir) =>
        TryFindModelFiles(voice, TtsDirectory, out model, out tokens, out dataDir);

    public static bool TryFindModelFiles(PiperVoice voice, string ttsDirectory, out string model, out string tokens, out string dataDir)
    {
        var dir = Path.Combine(ttsDirectory, voice.Folder);
        model = Path.Combine(dir, voice.ModelFile);
        tokens = Path.Combine(dir, "tokens.txt");
        dataDir = Path.Combine(dir, "espeak-ng-data");
        return File.Exists(model) && File.Exists(tokens) && Directory.Exists(dataDir);
    }

    public static string UrlOf(PiperVoice voice) => DownloadBase + voice.Archive;
}

/// <summary>Baixa e extrai uma voz Piper (tar.bz2 do GitHub do sherpa-onnx) para models\tts.</summary>
public static class PiperVoiceInstaller
{
    public static async Task<(bool Ok, string Message)> DownloadAsync(PiperVoice voice, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var dir = PiperVoices.TtsDirectory;
        Directory.CreateDirectory(dir);
        var archive = Path.Combine(dir, voice.Archive + ".part");
        try
        {
            progress?.Report($"Baixando a voz {voice.Label} ({voice.SizeMb} MB)…");
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("CurvaUmVoice/1.0");
            using var response = await http.GetAsync(PiperVoices.UrlOf(voice), HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                return (false, $"Falha no download da voz {voice.Label}: HTTP {(int)response.StatusCode}.");
            }

            var total = response.Content.Headers.ContentLength ?? 0;
            await using (var source = await response.Content.ReadAsStreamAsync(ct))
            await using (var destination = File.Create(archive))
            {
                var buffer = new byte[81920];
                long done = 0;
                long lastReport = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct)) > 0)
                {
                    await destination.WriteAsync(buffer.AsMemory(0, read), ct);
                    done += read;
                    if (progress is not null && total > 0 && done - lastReport >= 8 * 1024 * 1024)
                    {
                        lastReport = done;
                        progress.Report($"Baixando {voice.Label}: {(int)(done * 100 / total)}%");
                    }
                }
            }

            progress?.Report("Extraindo a voz…");
            var extract = await ExtractTarBz2Async(archive, dir, ct);
            if (!extract.Ok) return (false, extract.Message);

            if (!PiperVoices.TryFindModelFiles(voice, dir, out _, out _, out _))
            {
                return (false, "O pacote baixado não contém os arquivos esperados (onnx/tokens/espeak-ng-data).");
            }

            progress?.Report($"Voz {voice.Label} pronta.");
            return (true, $"Voz {voice.Label} instalada.");
        }
        catch (OperationCanceledException)
        {
            return (false, "Download cancelado.");
        }
        catch (Exception ex)
        {
            return (false, $"Falha ao baixar a voz {voice.Label}: {ex.Message}");
        }
        finally
        {
            try
            {
                if (File.Exists(archive)) File.Delete(archive);
            }
            catch (Exception)
            {
                // arquivo temporario pode ficar; nao impede o uso
            }
        }
    }

    private static async Task<(bool Ok, string Message)> ExtractTarBz2Async(string archive, string destination, CancellationToken ct)
    {
        try
        {
            // sempre o tar.exe do Windows (bsdtar); o tar do Git Bash/MSYS nao entende caminhos C:\
            var tarExe = Path.Combine(Environment.SystemDirectory, "tar.exe");
            if (!File.Exists(tarExe)) tarExe = "tar.exe";
            var psi = new ProcessStartInfo(tarExe, $"-xjf \"{archive}\" -C \"{destination}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };
            using var process = Process.Start(psi);
            if (process is null) return (false, "tar.exe não encontrado no Windows (necessário para extrair o pacote .tar.bz2).");
            var error = await process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            return process.ExitCode == 0 ? (true, "") : (false, $"Falha ao extrair o pacote: {error.Trim()}");
        }
        catch (Exception ex)
        {
            return (false, $"Falha ao extrair o pacote: {ex.Message}");
        }
    }
}
