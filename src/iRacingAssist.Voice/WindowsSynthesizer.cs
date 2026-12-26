using System.Speech.AudioFormat;
using System.Speech.Synthesis;

namespace iRacingAssist.Voice;

/// <summary>
/// Fala pela voz SAPI do Windows (padrao do sistema), com o efeito de radio de equipe e os
/// bips de abertura/fechamento. Sintetiza em PCM 16 kHz mono e entrega ao SpeechOutput.
/// </summary>
public sealed class WindowsSynthesizer : ISpeechSynthesizer
{
    private const int SampleRate = 16000;

    private readonly SpeechSynthesizer? _synth;
    private readonly object _synthLock = new();
    private readonly MemoryStream _buffer = new(64 * 1024);
    private readonly SpeechOutput _output;

    private string _activeVoice = "";
    private string _status = "";

    public WindowsSynthesizer(string preferredVoice = "", int volume = 80, int rate = 0)
    {
        _output = new SpeechOutput(Synthesize, "iRacingAssist.Speech") { Volume = volume, Rate = rate };
        try
        {
            _synth = new SpeechSynthesizer();

            var ptBr = _synth.GetInstalledVoices()
                .Where(v => v.Enabled && v.VoiceInfo.Culture.Name.StartsWith("pt", StringComparison.OrdinalIgnoreCase))
                .Select(v => v.VoiceInfo.Name)
                .ToList();
            PtBrVoices = ptBr;

            if (!string.IsNullOrWhiteSpace(preferredVoice) && ptBr.Contains(preferredVoice))
            {
                SelectVoiceCore(preferredVoice);
            }
            else if (ptBr.Count > 0)
            {
                SelectVoiceCore(ptBr[0]);
            }
            else
            {
                _activeVoice = _synth.Voice?.Name ?? "";
                _status = "Nenhuma voz pt-BR instalada; usando a voz padrão do Windows.";
            }

            IsAvailable = true;
            if (_status.Length == 0) _status = $"Voz: {_activeVoice}";
        }
        catch (Exception ex)
        {
            IsAvailable = false;
            _status = $"Síntese de voz indisponível: {ex.Message}";
            PtBrVoices = Array.Empty<string>();
        }
    }

    public bool IsAvailable { get; }
    public bool IsSpeaking => _output.IsSpeaking;
    public string ActiveVoiceName => _activeVoice;
    public string StatusMessage => _output.LastError.Length > 0 ? $"{_status} (falha: {_output.LastError})" : _status;
    public IReadOnlyList<string> PtBrVoices { get; }
    public int Volume { get => _output.Volume; set => _output.Volume = value; }
    public int Rate { get => _output.Rate; set => _output.Rate = value; }
    public bool RadioEffectEnabled { get => _output.RadioEffectEnabled; set => _output.RadioEffectEnabled = value; }
    public bool BeepsEnabled { get => _output.BeepsEnabled; set => _output.BeepsEnabled = value; }
    public int OutputDeviceNumber { get => _output.OutputDeviceNumber; set => _output.OutputDeviceNumber = value; }

    private void SelectVoiceCore(string name)
    {
        lock (_synthLock)
        {
            _synth!.SelectVoice(name);
        }

        _activeVoice = name;
        _status = $"Voz: {name}";
    }

    public bool TrySelectVoice(string name)
    {
        if (!IsAvailable || string.IsNullOrWhiteSpace(name)) return false;
        try
        {
            SelectVoiceCore(name);
            return true;
        }
        catch (ArgumentException)
        {
            _status = $"Voz '{name}' não está instalada neste Windows.";
            return false;
        }
    }

    public void Speak(string text)
    {
        if (!IsAvailable || _synth is null || string.IsNullOrWhiteSpace(text)) return;
        _output.Speak(text);
    }

    public void Stop()
    {
        _output.Stop();
        try
        {
            lock (_synthLock)
            {
                _synth?.SpeakAsyncCancelAll();
            }
        }
        catch (Exception)
        {
        }
    }

    private SynthesizedAudio? Synthesize(string text)
    {
        if (_synth is null) return null;
        lock (_synthLock)
        {
            var synth = _synth;
            _buffer.SetLength(0);
            synth.Rate = Math.Clamp(_output.Rate, -10, 10);
            synth.SetOutputToAudioStream(_buffer, new SpeechAudioFormatInfo(SampleRate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            try
            {
                synth.Speak(text);
            }
            finally
            {
                synth.SetOutputToNull();
            }

            var pcm = _buffer.ToArray();
            var count = pcm.Length / 2;
            var samples = new float[count];
            for (var i = 0; i < count; i++) samples[i] = BitConverter.ToInt16(pcm, i * 2) / 32768f;
            return new SynthesizedAudio(samples, SampleRate);
        }
    }

    public void Dispose()
    {
        _output.Dispose();
        lock (_synthLock)
        {
            if (IsAvailable) _synth?.Dispose();
        }

        _buffer.Dispose();
    }
}
