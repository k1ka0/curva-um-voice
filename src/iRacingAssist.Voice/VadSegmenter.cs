namespace iRacingAssist.Voice;

/// <summary>
/// Segmentador por energia: corta a fala em trechos (fim de frase = silencio sustentado).
/// Trabalha em quadros de 30 ms (16 kHz mono). Puro, testavel sem microfone.
/// </summary>
public sealed class VadSegmenter
{
    public const int FrameMs = 30;

    private readonly int _frameSamples;
    private readonly double _startRms;
    private readonly double _endRms;
    private readonly int _endSilenceFrames;
    private readonly int _minSpeechFrames;
    private readonly int _maxSegmentFrames;
    private readonly int _preRollFrames;

    private readonly List<float> _segment = new();
    private readonly List<float[]> _preRoll = new();
    private int _silenceFrames;
    private int _speechFrames;
    private int _totalFrames;

    public VadSegmenter(int sampleRate = 16000, double startRms = 0.012, double endRms = 0.008,
        int endSilenceMs = 650, int minSpeechMs = 250, int maxSegmentMs = 15000)
    {
        _frameSamples = Math.Max(1, sampleRate * FrameMs / 1000);
        _startRms = startRms;
        _endRms = endRms;
        _endSilenceFrames = Math.Max(1, endSilenceMs / FrameMs);
        _minSpeechFrames = Math.Max(1, minSpeechMs / FrameMs);
        _maxSegmentFrames = Math.Max(1, maxSegmentMs / FrameMs);
        _preRollFrames = Math.Max(0, 200 / FrameMs);
    }

    public bool IsSpeaking { get; private set; }

    public void Reset()
    {
        _segment.Clear();
        _preRoll.Clear();
        IsSpeaking = false;
        _silenceFrames = 0;
        _speechFrames = 0;
        _totalFrames = 0;
    }

    /// <summary>Alimenta amostras (qualquer tamanho); devolve os trechos de fala que terminaram.</summary>
    public List<float[]> Feed(ReadOnlySpan<float> samples)
    {
        var completed = new List<float[]>();
        var offset = 0;
        while (offset + _frameSamples <= samples.Length)
        {
            ProcessFrame(samples.Slice(offset, _frameSamples), completed);
            offset += _frameSamples;
        }

        return completed;
    }

    private void ProcessFrame(ReadOnlySpan<float> frame, List<float[]> completed)
    {
        var rms = Rms(frame);

        if (!IsSpeaking)
        {
            if (rms > _startRms)
            {
                IsSpeaking = true;
                _speechFrames = 1;
                _totalFrames = 1;
                _silenceFrames = 0;
                _segment.Clear();
                foreach (var previous in _preRoll) _segment.AddRange(previous);
                _preRoll.Clear();
                _segment.AddRange(frame.ToArray());
            }
            else if (_preRollFrames > 0)
            {
                _preRoll.Add(frame.ToArray());
                if (_preRoll.Count > _preRollFrames) _preRoll.RemoveAt(0);
            }

            return;
        }

        _segment.AddRange(frame.ToArray());
        _totalFrames++;

        if (rms > _startRms) _speechFrames++;
        if (rms < _endRms) _silenceFrames++;
        else _silenceFrames = 0;

        if (_silenceFrames < _endSilenceFrames && _totalFrames < _maxSegmentFrames) return;

        if (_speechFrames >= _minSpeechFrames && _segment.Count > 0)
        {
            completed.Add(_segment.ToArray());
        }

        IsSpeaking = false;
        _segment.Clear();
        _preRoll.Clear();
        _silenceFrames = 0;
        _speechFrames = 0;
        _totalFrames = 0;
    }

    /// <summary>
    /// Encerra a escuta: devolve o trecho em andamento (hold-to-talk solta o botao antes de completar
    /// o silencio final). Retorna null se nada com fala suficiente foi acumulado.
    /// </summary>
    public float[]? Flush()
    {
        if (!IsSpeaking) return null;
        var segment = _speechFrames >= _minSpeechFrames && _segment.Count > 0 ? _segment.ToArray() : null;
        Reset();
        return segment;
    }

    private static double Rms(ReadOnlySpan<float> frame)
    {
        double sum = 0;
        for (var i = 0; i < frame.Length; i++) sum += frame[i] * frame[i];
        return Math.Sqrt(sum / frame.Length);
    }
}
