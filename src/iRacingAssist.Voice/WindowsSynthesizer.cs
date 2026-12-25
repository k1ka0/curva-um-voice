using System.Speech.Synthesis;

namespace iRacingAssist.Voice;

/// <summary>Fala pela voz SAPI do Windows (padrão do sistema, sem dependências externas).</summary>
public sealed class WindowsSynthesizer : ISpeechSynthesizer
{
    private readonly SpeechSynthesizer? _synth;
    private string _activeVoice = "";
    private string _status = "";

    public WindowsSynthesizer(string preferredVoice = "", int volume = 80, int rate = 0)
    {
        try
        {
            _synth = new SpeechSynthesizer();
            _synth.SetOutputToDefaultAudioDevice();
            Volume = volume;
            Rate = rate;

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
    public string ActiveVoiceName => _activeVoice;
    public string StatusMessage => _status;
    public IReadOnlyList<string> PtBrVoices { get; }
    public int Volume { get; set; } = 80;
    public int Rate { get; set; }

    private void SelectVoiceCore(string name)
    {
        _synth!.SelectVoice(name);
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
        try
        {
            _synth.Volume = Math.Clamp(Volume, 0, 100);
            _synth.Rate = Math.Clamp(Rate, -10, 10);
            _synth.SpeakAsyncCancelAll();
            _synth.SpeakAsync(text);
        }
        catch (Exception ex)
        {
            _status = $"Falha ao falar: {ex.Message}";
        }
    }

    public void Stop()
    {
        if (!IsAvailable || _synth is null) return;
        try
        {
            _synth.SpeakAsyncCancelAll();
        }
        catch (Exception)
        {
        }
    }

    public void Dispose()
    {
        _synth?.Dispose();
    }
}
