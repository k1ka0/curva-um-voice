namespace iRacingAssist.Voice.Dsp;

/// <summary>
/// Timbre de radio de equipe (pit wall): passa-faixa 250 Hz - 4,6 kHz, presenca em
/// 1,7 - 3,3 kHz, saturacao suave e um chiado de fundo bem discreto.
/// Receita adaptada do que o iRacing AI Radio usa (Python/scipy) para o mesmo efeito.
/// </summary>
public static class RadioEffect
{
    public const double LowCutHz = 250.0;
    public const double HighCutHz = 4600.0;
    public const double PresenceLowHz = 1700.0;
    public const double PresenceHighHz = 3300.0;
    public const double PresenceGain = 0.22;
    public const double Drive = 1.45;
    public const double HissLevel = 0.004;
    public const double PeakTarget = 0.9;

    public static float[] Process(float[] samples, int sampleRate = 16000, int seed = 12345)
    {
        if (samples.Length == 0) return samples;

        var highPass = Biquad.HighPass(sampleRate, LowCutHz);
        var lowPass = Biquad.LowPass(sampleRate, HighCutHz);
        var presenceHigh = Biquad.HighPass(sampleRate, PresenceLowHz, 0.9);
        var presenceLow = Biquad.LowPass(sampleRate, PresenceHighHz, 0.9);
        var hissHigh = Biquad.HighPass(sampleRate, LowCutHz);
        var hissLow = Biquad.LowPass(sampleRate, HighCutHz);
        var rng = new Random(seed);
        var driveNorm = 1.0 / Math.Tanh(Drive);

        var output = new float[samples.Length];
        var peak = 0.0;
        for (var i = 0; i < samples.Length; i++)
        {
            float x = lowPass.Process(highPass.Process(samples[i]));
            float presence = presenceLow.Process(presenceHigh.Process(x));
            double y = x + PresenceGain * presence;
            var shaped = (float)(Math.Tanh(Drive * y) * driveNorm);
            shaped += hissLow.Process(hissHigh.Process((float)((rng.NextDouble() * 2 - 1) * HissLevel)));
            output[i] = shaped;
            y = shaped;
            var abs = Math.Abs(y);
            if (abs > peak) peak = abs;
        }

        if (peak > 1e-6)
        {
            var gain = (float)(PeakTarget / peak);
            for (var i = 0; i < output.Length; i++) output[i] *= gain;
        }

        return output;
    }
}
