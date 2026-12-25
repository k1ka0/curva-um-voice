using System.Speech.Synthesis;
using iRacingAssist.Voice;

namespace iRacingAssist.Tests;

public class SpeechEngineTests
{
    [Fact]
    public void Sintese_GeraAudioEmWav()
    {
        var support = SpeechSupport.Probe();
        if (!support.HasPtBrVoice) return;   // máquina sem voz pt-BR: nada a medir

        var path = Path.Combine(Path.GetTempPath(), $"iracingassist-probe-{Guid.NewGuid():N}.wav");
        try
        {
            using var synth = new SpeechSynthesizer();
            var voice = synth.GetInstalledVoices()
                .First(v => v.VoiceInfo.Culture.Name.StartsWith("pt", StringComparison.OrdinalIgnoreCase));
            synth.SelectVoice(voice.VoiceInfo.Name);
            synth.SetOutputToWaveFile(path);
            synth.Speak("Você tem dezoito litros e cinco décimos de combustível.");
            synth.SetOutputToNull();

            var length = new FileInfo(path).Length;
            Assert.True(length > 10000, $"WAV gerado com apenas {length} bytes");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void WindowsSynthesizer_CarregaVozPtBr()
    {
        var support = SpeechSupport.Probe();
        if (!support.HasPtBrVoice) return;

        using var synth = new WindowsSynthesizer();
        Assert.True(synth.IsAvailable);
        Assert.False(string.IsNullOrWhiteSpace(synth.ActiveVoiceName));
        Assert.Contains(synth.PtBrVoices, v => v.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void WindowsSynthesizer_VozInexistente_NaoQuebra()
    {
        using var synth = new WindowsSynthesizer(preferredVoice: "Voz que não existe");
        Assert.False(synth.TrySelectVoice("Voz que não existe"));
        Assert.True(synth.IsAvailable == false || !string.IsNullOrWhiteSpace(synth.ActiveVoiceName));
    }

    [Fact]
    public void Reconhecedor_ReportaSituacaoSemLancar()
    {
        using var recognizer = new WindowsRecognizer();

        Assert.False(string.IsNullOrWhiteSpace(recognizer.StatusMessage));
        if (!recognizer.IsAvailable)
        {
            Assert.Contains("Fala", recognizer.StatusMessage);
        }
    }

    [Fact]
    public void Fabrica_EscolheOMelhorReconhecedorDisponivel()
    {
        using var recognizer = SpeechSupport.CreateRecognizer();

        Assert.False(string.IsNullOrWhiteSpace(recognizer.StatusMessage));
        if (File.Exists(WhisperRecognizer.DefaultModelPath))
        {
            // com o modelo Whisper presente, ele e o motor (permite escolher o microfone)
            Assert.IsType<WhisperRecognizer>(recognizer);
            Assert.True(recognizer.IsAvailable);
        }
        else if (WinRtRecognizer.IsSupported())
        {
            Assert.IsType<WinRtRecognizer>(recognizer);
            Assert.True(recognizer.IsAvailable);
        }
    }
}
