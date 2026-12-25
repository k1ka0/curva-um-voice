using iRacingAssist.Voice.Dsp;

namespace iRacingAssist.Tests;

public class RadioDspTests
{
    private const int Rate = 16000;

    [Fact]
    public void Bips_TemAsDuracoesDaReceita()
    {
        var open = RadioBeeps.Open(Rate);
        var close = RadioBeeps.Close(Rate);

        // open = 18ms + 62ms + 45ms = 125ms -> 2000 amostras
        Assert.Equal((int)(Rate * (18 + 62 + 45) / 1000.0), open.Length);
        // close = 35ms + 52ms + 22ms = 109ms -> 1744 amostras
        Assert.Equal((int)(Rate * (35 + 52 + 22) / 1000.0), close.Length);
        Assert.Contains(open, s => Math.Abs(s) > 0.05f);
        Assert.Contains(close, s => Math.Abs(s) > 0.05f);
    }

    [Fact]
    public void Tom_NaFrequenciaPedida()
    {
        var tone = RadioBeeps.Tone(1000, 100, Rate, 0.5, 0.0);
        // 100 ms a 1 kHz -> 100 ciclos completos: conta cruzamentos por zero no miolo
        var crossings = 0;
        for (var i = tone.Length / 4; i < tone.Length * 3 / 4; i++)
        {
            if ((tone[i - 1] <= 0 && tone[i] > 0)) crossings++;
        }

        var esperado = (int)Math.Round(1000 * (tone.Length / 2.0) / Rate);
        Assert.InRange(crossings, esperado - 2, esperado + 2);
    }

    [Fact]
    public void FiltroDeRadio_MantemTamanhoEPicoControlado()
    {
        var samples = GenerateSweep(Rate, 0.5);

        var output = RadioEffect.Process(samples, Rate);

        Assert.Equal(samples.Length, output.Length);
        Assert.True(output.Max(Math.Abs) <= 0.9001f);
        Assert.True(output.Max(Math.Abs) > 0.5f);
    }

    [Fact]
    public void FiltroDeRadio_CortaAgudosForaDaFaixa()
    {
        // tom de 7 kHz (acima do corte de 4,6 kHz) deve sair bem menor que um tom de 1 kHz
        var high = RadioEffect.Process(PureTone(7000, 1.0, 0.6), Rate);
        var mid = RadioEffect.Process(PureTone(1000, 1.0, 0.6), Rate);

        var rmsHigh = Rms(high);
        var rmsMid = Rms(mid);
        Assert.True(rmsHigh < rmsMid * 0.5, $"agudo {rmsHigh:0.000} deveria ser bem menor que o medio {rmsMid:0.000}");
    }

    [Fact]
    public void FiltroDeRadio_SinalVazio_NaoQuebra()
    {
        Assert.Empty(RadioEffect.Process(Array.Empty<float>(), Rate));
    }

    private static float[] PureTone(double freq, double seconds, double amplitude)
    {
        var n = (int)(Rate * seconds);
        var buffer = new float[n];
        for (var i = 0; i < n; i++) buffer[i] = (float)(Math.Sin(2 * Math.PI * freq * i / Rate) * amplitude);
        return buffer;
    }

    private static float[] GenerateSweep(int rate, double seconds)
    {
        var n = (int)(rate * seconds);
        var buffer = new float[n];
        for (var i = 0; i < n; i++)
        {
            var t = i / (double)rate;
            buffer[i] = (float)(0.5 * Math.Sin(2 * Math.PI * (300 + 3000 * t) * t));
        }

        return buffer;
    }

    private static double Rms(float[] samples)
    {
        double sum = 0;
        for (var i = samples.Length / 4; i < samples.Length; i++) sum += samples[i] * samples[i];
        return Math.Sqrt(sum / (samples.Length - samples.Length / 4));
    }
}
