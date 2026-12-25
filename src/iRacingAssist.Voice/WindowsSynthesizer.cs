using System.IO;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Text;
using iRacingAssist.Voice.Dsp;
using NAudio.Wave;

namespace iRacingAssist.Voice;

/// <summary>
/// Fala pela voz SAPI do Windows (padrao do sistema), com o efeito de radio de equipe e os
/// bips de abertura/fechamento. Sintetiza em PCM 16 kHz mono, passa pelo filtro e toca com NAudio.
/// </summary>
public sealed class WindowsSynthesizer : ISpeechSynthesizer
{
    private const int SampleRate = 16000;

    private readonly SpeechSynthesizer? _synth;
    private readonly object _synthLock = new();
    private readonly object _queueLock = new();
    private readonly Queue<string> _pending = new();
    private readonly Thread _worker;
    private readonly MemoryStream _buffer = new(64 * 1024);

    private WaveOut? _player;
    private int _generation;
    private bool _disposed;

    private string _activeVoice = "";
    private string _status = "";

    public WindowsSynthesizer(string preferredVoice = "", int volume = 80, int rate = 0)
    {
        try
        {
            _synth = new SpeechSynthesizer();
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

        _worker = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "iRacingAssist.Speech",
        };
        _worker.Start();
    }

    public bool IsAvailable { get; }

    public bool IsSpeaking
    {
        get
        {
            lock (_queueLock)
            {
                return _player is not null || _pending.Count > 0;
            }
        }
    }
    public string ActiveVoiceName => _activeVoice;
    public string StatusMessage => _status;
    public IReadOnlyList<string> PtBrVoices { get; }
    public int Volume { get; set; } = 80;
    public int Rate { get; set; }
    public bool RadioEffectEnabled { get; set; } = true;
    public bool BeepsEnabled { get; set; } = true;
    public int OutputDeviceNumber { get; set; } = AudioDevices.SystemDefault;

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

        lock (_queueLock)
        {
            _pending.Clear();
            _pending.Enqueue(text);
            _generation++;
            Monitor.PulseAll(_queueLock);
        }
    }

    public void Stop()
    {
        lock (_queueLock)
        {
            _pending.Clear();
            _generation++;
            Monitor.PulseAll(_queueLock);
        }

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

        StopPlayer();
    }

    private void WorkerLoop()
    {
        while (!_disposed)
        {
            string? text = null;
            int generation;
            lock (_queueLock)
            {
                while (_pending.Count == 0 && !_disposed)
                {
                    Monitor.Wait(_queueLock, 250);
                }

                if (_disposed) return;
                if (_pending.Count > 0)
                {
                    text = _pending.Dequeue();
                    generation = _generation;
                }
                else
                {
                    continue;
                }
            }

            if (text is not null)
            {
                try
                {
                    PlayClip(text, generation);
                }
                catch (Exception ex)
                {
                    _status = $"Falha ao falar: {ex.Message}";
                }
            }
        }
    }

    private void PlayClip(string text, int generation)
    {
        float[] samples;
        lock (_synthLock)
        {
            var synth = _synth!;
            _buffer.SetLength(0);
            synth.Rate = Math.Clamp(Rate, -10, 10);
            synth.SetOutputToAudioStream(_buffer, new SpeechAudioFormatInfo(SampleRate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            try
            {
                synth.Speak(text);
            }
            finally
            {
                synth.SetOutputToNull();
            }

            samples = Pcm16ToFloat(_buffer.ToArray());
        }

        if (samples.Length == 0 || IsStale(generation)) return;

        if (RadioEffectEnabled) samples = RadioEffect.Process(samples, SampleRate);

        var gain = Math.Clamp(Volume, 0, 100) / 100f;
        if (Math.Abs(gain - 1f) > 0.001f)
        {
            for (var i = 0; i < samples.Length; i++) samples[i] *= gain;
        }

        if (BeepsEnabled)
        {
            var open = RadioBeeps.Open(SampleRate);
            var close = RadioBeeps.Close(SampleRate);
            var all = new float[open.Length + samples.Length + close.Length];
            open.CopyTo(all, 0);
            samples.CopyTo(all, open.Length);
            close.CopyTo(all, open.Length + samples.Length);
            samples = all;
        }

        PlaySamples(samples, generation);
    }

    private void PlaySamples(float[] samples, int generation)
    {
        var pcm = FloatToPcm16(samples);
        using var stream = new RawSourceWaveStream(new MemoryStream(pcm), new WaveFormat(SampleRate, 16, 1));
        WaveOut player;
        try
        {
            player = new WaveOut { DeviceNumber = OutputDeviceNumber };
        }
        catch (Exception)
        {
            // dispositivo salvo pode ter sumido: cai no padrao do Windows
            player = new WaveOut();
        }
        lock (_queueLock)
        {
            if (generation != _generation)
            {
                player.Dispose();
                return;
            }

            _player = player;
        }

        try
        {
            player.Init(stream);
            player.Play();
            while (player.PlaybackState == PlaybackState.Playing && !IsStale(generation) && !_disposed)
            {
                Thread.Sleep(15);
            }
        }
        finally
        {
            lock (_queueLock)
            {
                if (ReferenceEquals(_player, player)) _player = null;
            }

            try
            {
                player.Stop();
            }
            catch (Exception)
            {
            }

            player.Dispose();
        }
    }

    private bool IsStale(int generation)
    {
        lock (_queueLock)
        {
            return generation != _generation;
        }
    }

    private void StopPlayer()
    {
        WaveOut? player;
        lock (_queueLock)
        {
            player = _player;
        }

        try
        {
            player?.Stop();
        }
        catch (Exception)
        {
        }
    }

    private static float[] Pcm16ToFloat(byte[] pcm)
    {
        var count = pcm.Length / 2;
        var samples = new float[count];
        for (var i = 0; i < count; i++)
        {
            samples[i] = BitConverter.ToInt16(pcm, i * 2) / 32768f;
        }

        return samples;
    }

    private static byte[] FloatToPcm16(float[] samples)
    {
        var pcm = new byte[samples.Length * 2];
        for (var i = 0; i < samples.Length; i++)
        {
            var value = (short)Math.Clamp(samples[i] * 32767f, -32768f, 32767f);
            BitConverter.GetBytes(value).CopyTo(pcm, i * 2);
        }

        return pcm;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_queueLock)
        {
            _pending.Clear();
            Monitor.PulseAll(_queueLock);
        }

        StopPlayer();
        lock (_synthLock)
        {
            if (IsAvailable) _synth?.Dispose();
        }

        _worker.Join(500);
        _buffer.Dispose();
    }
}
