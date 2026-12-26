using System.Text;
using iRacingAssist.Voice.Dsp;
using NAudio.Wave;

namespace iRacingAssist.Voice;

/// <summary>Amostras sintetizadas por um motor de voz (SAPI, Piper...).</summary>
public sealed record SynthesizedAudio(float[] Samples, int SampleRate);

/// <summary>
/// Fila de fala + efeito de radio + bips + saida NAudio, compartilhada pelos motores de sintese
/// (Windows SAPI e Piper/sherpa-onnx). O motor so precisa devolver as amostras PCM em float.
/// </summary>
internal sealed class SpeechOutput : IDisposable
{
    private readonly Func<string, SynthesizedAudio?> _synthesize;
    private readonly object _queueLock = new();
    private readonly Queue<string> _pending = new();
    private readonly Thread _worker;
    private WaveOut? _player;
    private bool _busy;
    private int _generation;
    private bool _disposed;

    public SpeechOutput(Func<string, SynthesizedAudio?> synthesize, string threadName)
    {
        _synthesize = synthesize;
        _worker = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = threadName,
        };
        _worker.Start();
    }

    public int Volume { get; set; } = 80;
    public int Rate { get; set; }
    public bool RadioEffectEnabled { get; set; } = true;
    public bool BeepsEnabled { get; set; } = true;
    public int OutputDeviceNumber { get; set; } = AudioDevices.SystemDefault;
    public string LastError { get; private set; } = "";

    public bool IsSpeaking
    {
        get
        {
            lock (_queueLock)
            {
                return _busy || _player is not null || _pending.Count > 0;
            }
        }
    }

    public void Speak(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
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
                    _busy = true;
                }
                else
                {
                    continue;
                }
            }

            if (text is null) continue;
            try
            {
                PlayClip(text, generation);
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            finally
            {
                lock (_queueLock)
                {
                    _busy = false;
                }
            }
        }
    }

    private void PlayClip(string text, int generation)
    {
        var audio = _synthesize(text);
        if (audio is null || audio.Samples.Length == 0 || IsStale(generation)) return;

        var samples = audio.Samples;
        var rate = Math.Clamp(audio.SampleRate, 8000, 48000);

        if (RadioEffectEnabled) samples = RadioEffect.Process(samples, rate);

        var gain = Math.Clamp(Volume, 0, 100) / 100f;
        if (Math.Abs(gain - 1f) > 0.001f)
        {
            for (var i = 0; i < samples.Length; i++) samples[i] *= gain;
        }

        if (BeepsEnabled)
        {
            var open = RadioBeeps.Open(rate);
            var close = RadioBeeps.Close(rate);
            var all = new float[open.Length + samples.Length + close.Length];
            open.CopyTo(all, 0);
            samples.CopyTo(all, open.Length);
            close.CopyTo(all, open.Length + samples.Length);
            samples = all;
        }

        PlaySamples(samples, rate, generation);
    }

    private void PlaySamples(float[] samples, int rate, int generation)
    {
        var pcm = FloatToPcm16(samples);
        using var stream = new RawSourceWaveStream(new MemoryStream(pcm), new WaveFormat(rate, 16, 1));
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
            _busy = false;
            Monitor.PulseAll(_queueLock);
        }

        StopPlayer();
        _worker.Join(500);
    }
}
