using SherpaOnnx;

namespace iRacingAssist.Voice;

/// <summary>
/// Voz neural local: Piper (VITS) rodando pelo sherpa-onnx (NuGet org.k2fsa.sherpa.onnx, MIT),
/// em CPU. Carrega o modelo pt-BR baixado em models\tts; entrega as amostras ao SpeechOutput
/// (mesmo efeito de radio, bips, volume e saida do WindowsSynthesizer).
/// </summary>
public sealed class PiperSynthesizer : ISpeechSynthesizer
{
    private readonly OfflineTts? _tts;
    private readonly SpeechOutput _output;
    private readonly string _activeName;
    private string _status = "";

    public PiperSynthesizer(string? voiceId = null, int volume = 80, int rate = 0, string? ttsDirectory = null)
    {
        var voice = PiperVoices.Find(voiceId);
        _output = new SpeechOutput(Synthesize, "CurvaUmVoice.PiperSpeech") { Volume = volume, Rate = rate };
        _activeName = $"{voice.Label} (Piper)";

        if (!PiperVoices.TryFindModelFiles(voice, ttsDirectory ?? PiperVoices.TtsDirectory, out var model, out var tokens, out var dataDir))
        {
            IsAvailable = false;
            _status = $"Voz Piper '{voice.Label}' não baixada (Configuração → Voz → Baixar voz Piper).";
            PtBrVoices = Array.Empty<string>();
            return;
        }

        try
        {
            var config = new OfflineTtsConfig();
            config.Model.Vits.Model = model;
            config.Model.Vits.Tokens = tokens;
            config.Model.Vits.DataDir = dataDir;
            config.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
            config.Model.Debug = 0;
            config.Model.Provider = "cpu";
            config.MaxNumSentences = 1;
            config.RuleFsts = "";
            config.RuleFars = "";
            _tts = new OfflineTts(config);
            IsAvailable = true;
            _status = $"Voz neural local: {_activeName}";
            PtBrVoices = new[] { voice.Label };
        }
        catch (Exception ex)
        {
            IsAvailable = false;
            _status = $"Falha ao carregar a voz Piper: {ex.Message}";
            PtBrVoices = Array.Empty<string>();
        }
    }

    public bool IsAvailable { get; }
    public bool IsSpeaking => _output.IsSpeaking;
    public string ActiveVoiceName => _activeName;
    public string StatusMessage => _output.LastError.Length > 0 ? $"{_status} (falha: {_output.LastError})" : _status;
    public IReadOnlyList<string> PtBrVoices { get; }
    public int Volume { get => _output.Volume; set => _output.Volume = value; }
    public int Rate { get => _output.Rate; set => _output.Rate = value; }
    public bool RadioEffectEnabled { get => _output.RadioEffectEnabled; set => _output.RadioEffectEnabled = value; }
    public bool BeepsEnabled { get => _output.BeepsEnabled; set => _output.BeepsEnabled = value; }
    public int OutputDeviceNumber { get => _output.OutputDeviceNumber; set => _output.OutputDeviceNumber = value; }

    /// <summary>A troca de voz Piper e feita criando outro sintetizador (a selecao vive na Configuracao).</summary>
    public bool TrySelectVoice(string name)
    {
        _status = "Troque a voz Piper em Configuração → Voz (Windows/Piper e a voz).";
        return false;
    }

    public void Speak(string text)
    {
        if (!IsAvailable || _tts is null || string.IsNullOrWhiteSpace(text)) return;
        _output.Speak(text);
    }

    public void Stop() => _output.Stop();

    private SynthesizedAudio? Synthesize(string text)
    {
        if (_tts is null) return null;
        // Rate -10..+10 (SAPI) mapeado para a velocidade do Piper (0,4..1,6)
        var speed = (float)Math.Clamp(1.0 + _output.Rate * 0.06, 0.4, 1.6);
        var audio = _tts.Generate(text, speed, 0);
        if (audio.NumSamples == 0) return null;
        return new SynthesizedAudio(audio.Samples, audio.SampleRate);
    }

    public void Dispose()
    {
        _output.Dispose();
        _tts?.Dispose();
    }
}
