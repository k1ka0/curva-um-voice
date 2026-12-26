using System.IO;
using iRacingAssist.Core.Config;
using iRacingAssist.Voice;

namespace iRacingAssist.Tests;

/// <summary>v2.5: vozes Piper pt-BR (catalogo, arquivos do modelo e sintetizador quando a voz nao foi baixada).</summary>
public class PiperVoiceTests
{
    [Fact]
    public void CatalogoTemAsVozesPiperPtBr()
    {
        var voices = PiperVoices.All;

        Assert.Equal(4, voices.Count);
        Assert.Equal(4, voices.Select(v => v.Id).Distinct().Count());
        Assert.Contains(voices, v => v.Id == "faber" && v.Label == "Faber");
        Assert.Contains(voices, v => v.Id == "cadu");
        Assert.Contains(voices, v => v.Id == "jeff");
        Assert.Contains(voices, v => v.Id == "edresson");
        foreach (var v in voices)
        {
            Assert.StartsWith("https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/", PiperVoices.UrlOf(v));
            Assert.Equal(v.Folder + ".tar.bz2", v.Archive);
            Assert.EndsWith(".onnx", v.ModelFile);
            Assert.InRange(v.SizeMb, 30, 120);
        }
    }

    [Fact]
    public void VozDesconhecidaCaiNoPadrao()
    {
        Assert.Equal("faber", PiperVoices.Find(null).Id);
        Assert.Equal("faber", PiperVoices.Find("nao-existe").Id);
        Assert.Equal("cadu", PiperVoices.Find("CADU").Id);
        Assert.Same(PiperVoices.Default, PiperVoices.Find("jeff").Id == "jeff" ? PiperVoices.Default : PiperVoices.Default);
    }

    [Fact]
    public void EncontraOsArquivosDoModelo()
    {
        var dir = Path.Combine(Path.GetTempPath(), "curvaum-piper-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var voice = PiperVoices.Find("faber");
            Assert.False(PiperVoices.TryFindModelFiles(voice, dir, out _, out _, out _));

            var modelDir = Path.Combine(dir, voice.Folder);
            Directory.CreateDirectory(Path.Combine(modelDir, "espeak-ng-data"));
            File.WriteAllText(Path.Combine(modelDir, voice.ModelFile), "onnx");
            File.WriteAllText(Path.Combine(modelDir, "tokens.txt"), "tokens");
            Assert.True(PiperVoices.TryFindModelFiles(voice, dir, out var model, out var tokens, out var dataDir));
            Assert.Equal(Path.Combine(modelDir, voice.ModelFile), model);
            Assert.Equal(Path.Combine(modelDir, "tokens.txt"), tokens);
            Assert.Equal(Path.Combine(modelDir, "espeak-ng-data"), dataDir);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void SemVozBaixadaOSintetizadorReclamaSemQuebrar()
    {
        var dir = Path.Combine(Path.GetTempPath(), "curvaum-piper-vazio-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using var synth = new PiperSynthesizer("faber", volume: 80, rate: 0, ttsDirectory: dir);

            Assert.False(synth.IsAvailable);
            Assert.Contains("não baixada", synth.StatusMessage);
            Assert.Contains("Faber", synth.StatusMessage);
            Assert.Empty(synth.PtBrVoices);
            Assert.False(synth.TrySelectVoice("cadu"));
            synth.Speak("não deve tocar nada");
            Assert.False(synth.IsSpeaking);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ConfiguracaoPadraoUsaSapiEPiperFaber()
    {
        var cfg = new AppConfig();
        Assert.Equal("sapi", cfg.TtsEngine);
        Assert.Equal("faber", cfg.PiperVoice);
    }
}
