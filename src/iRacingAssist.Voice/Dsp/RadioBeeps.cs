namespace iRacingAssist.Voice.Dsp;

/// <summary>
/// Bips do radio (abertura e fechamento do PTT): chiado curto + tom + silencio,
/// no estilo do radio de transmissao da F1. Frequencias e duracoes conforme a receita
/// do iRacing AI Radio, reimplementadas aqui.
/// </summary>
public static class RadioBeeps
{
    public const double OpenBeepHz = 1680.0;
    public const int OpenBeepMs = 62;
    public const int OpenClickMs = 18;
    public const int OpenGapMs = 45;

    public const double CloseBeepHz = 1340.0;
    public const int CloseBeepMs = 52;
    public const int CloseGapMs = 35;
    public const int CloseSquelchMs = 22;

    public static float[] Open(int sampleRate = 16000)
    {
        return [
            .. Squelch(OpenClickMs, sampleRate, 0.11),
            .. Tone(OpenBeepHz, OpenBeepMs, sampleRate, 0.28, 0.12),
            .. Silence(OpenGapMs, sampleRate),
        ];
    }

    public static float[] Close(int sampleRate = 16000)
    {
        return [
            .. Silence(CloseGapMs, sampleRate),
            .. Tone(CloseBeepHz, CloseBeepMs, sampleRate, 0.22, 0.10),
            .. Squelch(CloseSquelchMs, sampleRate, 0.09),
        ];
    }

    public static float[] Tone(double freqHz, int durationMs, int sampleRate = 16000, double amplitude = 0.26, double harmonicMix = 0.14)
    {
        var n = Math.Max(1, (int)(sampleRate * durationMs / 1000.0));
        var buffer = new float[n];
        for (var i = 0; i < n; i++)
        {
            var t = i / (double)sampleRate;
            var tone = Math.Sin(2 * Math.PI * freqHz * t) + harmonicMix * Math.Sin(2 * Math.PI * freqHz * 2 * t);
            buffer[i] = (float)(tone * amplitude);
        }

        ApplyFade(buffer, sampleRate, 0.004);
        return buffer;
    }

    /// <summary>Estalo de squelch: ruido branco limitado entre 700 Hz e 3,1 kHz.</summary>
    public static float[] Squelch(int durationMs, int sampleRate = 16000, double amplitude = 0.12)
    {
        var n = Math.Max(1, (int)(sampleRate * durationMs / 1000.0));
        var highPass = Biquad.HighPass(sampleRate, 700.0);
        var lowPass = Biquad.LowPass(sampleRate, 3100.0);
        var rng = new Random(7);
        var buffer = new float[n];
        for (var i = 0; i < n; i++)
        {
            var noise = (float)((rng.NextDouble() * 2 - 1) * amplitude);
            buffer[i] = lowPass.Process(highPass.Process(noise));
        }

        var fade = Math.Max(1, n / 3);
        for (var i = 0; i < fade; i++)
        {
            buffer[i] *= (float)i / fade;
            buffer[n - 1 - i] *= (float)i / fade;
        }

        return buffer;
    }

    public static float[] Silence(int durationMs, int sampleRate = 16000) =>
        new float[Math.Max(1, (int)(sampleRate * durationMs / 1000.0))];

    private static void ApplyFade(float[] buffer, int sampleRate, double seconds)
    {
        var fade = Math.Min(buffer.Length / 2, Math.Max(1, (int)(sampleRate * seconds)));
        for (var i = 0; i < fade; i++)
        {
            var factor = (float)i / fade;
            buffer[i] *= factor;
            buffer[buffer.Length - 1 - i] *= factor;
        }
    }
}
