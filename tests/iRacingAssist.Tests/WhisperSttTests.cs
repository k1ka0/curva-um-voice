using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using iRacingAssist.Voice;

namespace iRacingAssist.Tests;

public class WhisperSttTests
{
    private const int Rate = 16000;

    [Fact]
    public void ModeloAusente_ExplicaOFalho()
    {
        var ok = WhisperRecognizer.TryCreate("C:/caminho/que/nao/existe/ggml.bin", 0, out var recognizer, out var error);

        Assert.False(ok);
        Assert.Null(recognizer);
        Assert.Contains("não encontrado", error);
    }

    [Fact]
    public void TranscreveFalaSintetizada_EmPortugues()
    {
        if (!File.Exists(WhisperRecognizer.DefaultModelPath)) return;   // modelo Whisper ainda nao baixado
        var support = SpeechSupport.Probe();
        if (!support.HasPtBrVoice) return;

        var samples = Synthesize("Quanto combustível tenho?", out var speechOk);
        if (!speechOk || samples.Length == 0) return;

        var ok = WhisperRecognizer.TryCreate(null, AudioDevices.SystemDefault, out var recognizer, out var error);
        Assert.True(ok, error);
        using var stt = recognizer!;

        var text = stt.TranscribeText(samples);

        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.Contains("combust", text, StringComparison.OrdinalIgnoreCase);

        // o texto reconhecido precisa casar com o interpretador do app
        var intent = Core.Commands.IntentParser.Parse(text);
        Assert.Equal(Core.Commands.EngineerIntent.GetFuelLevel, intent);
    }

    [Fact]
    public void TranscreveComandoDeBox()
    {
        if (!File.Exists(WhisperRecognizer.DefaultModelPath)) return;
        if (!SpeechSupport.Probe().HasPtBrVoice) return;

        var samples = Synthesize("Coloca trinta litros no box", out var speechOk);
        if (!speechOk || samples.Length == 0) return;

        Assert.True(WhisperRecognizer.TryCreate(null, AudioDevices.SystemDefault, out var recognizer, out var error), error);
        using var stt = recognizer!;

        var text = stt.TranscribeText(samples);

        Assert.Contains("litros", text, StringComparison.OrdinalIgnoreCase);
        var parsed = Core.Commands.CarCommandParser.TryParse(text, out var request);
        Assert.True(parsed, $"texto reconhecido nao virou comando: \"{text}\"");
        Assert.Equal(Core.Commands.CarRequestKind.FuelExact, request.Kind);
        Assert.Equal(30, request.Liters);
    }

    private static float[] Synthesize(string phrase, out bool ok)
    {
        ok = false;
        try
        {
            using var synth = new SpeechSynthesizer();
            var voice = synth.GetInstalledVoices()
                .FirstOrDefault(v => v.VoiceInfo.Culture.Name.StartsWith("pt", StringComparison.OrdinalIgnoreCase));
            if (voice is not null) synth.SelectVoice(voice.VoiceInfo.Name);

            using var stream = new MemoryStream();
            synth.SetOutputToAudioStream(stream, new SpeechAudioFormatInfo(Rate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            synth.Speak(phrase);
            synth.SetOutputToNull();

            var pcm = stream.ToArray();
            var samples = new float[pcm.Length / 2];
            for (var i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(pcm, i * 2) / 32768f;
            ok = true;
            return samples;
        }
        catch (Exception)
        {
            return Array.Empty<float>();
        }
    }
}
