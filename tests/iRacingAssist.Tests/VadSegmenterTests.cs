using iRacingAssist.Voice;

namespace iRacingAssist.Tests;

public class VadSegmenterTests
{
    private const int Rate = 16000;

    private static float[] Silence(double seconds) => new float[(int)(Rate * seconds)];

    private static float[] Tone(double seconds, double amplitude = 0.08, double freq = 300)
    {
        var n = (int)(Rate * seconds);
        var buffer = new float[n];
        for (var i = 0; i < n; i++) buffer[i] = (float)(amplitude * Math.Sin(2 * Math.PI * freq * i / Rate));
        return buffer;
    }

    private static float[] Concat(params float[][] parts) => parts.SelectMany(x => x).ToArray();

    [Fact]
    public void FalaCercadaDeSilencio_ViraUmSegmento()
    {
        var vad = new VadSegmenter(Rate);

        var segments = vad.Feed(Concat(Silence(0.5), Tone(0.6), Silence(1.0)));

        Assert.Single(segments);
        var seconds = segments[0].Length / (double)Rate;
        // fala (0,6 s) + parte do silencio final consumido ate fechar (0,65 s) + pre-roll (0,2 s)
        Assert.InRange(seconds, 0.6, 1.6);
    }

    [Fact]
    public void SilencioPuro_NaoGeraSegmento()
    {
        var vad = new VadSegmenter(Rate);

        var segments = vad.Feed(Silence(3.0));

        Assert.Empty(segments);
        Assert.False(vad.IsSpeaking);
    }

    [Fact]
    public void BlipCurto_EhIgnorado()
    {
        var vad = new VadSegmenter(Rate);

        var segments = vad.Feed(Concat(Silence(0.3), Tone(0.06), Silence(1.2)));

        Assert.Empty(segments);
    }

    [Fact]
    public void DuasFalasSeparadas_ViramDoisSegmentos()
    {
        var vad = new VadSegmenter(Rate);

        var segments = vad.Feed(Concat(Silence(0.3), Tone(0.5), Silence(1.2), Tone(0.5), Silence(1.2)));

        Assert.Equal(2, segments.Count);
    }

    [Fact]
    public void FalaLongaEhCortadaNoLimite()
    {
        var vad = new VadSegmenter(Rate, maxSegmentMs: 1000);

        var segments = vad.Feed(Tone(2.5));

        Assert.True(segments.Count >= 2);
        Assert.All(segments, s => Assert.True(s.Length / (double)Rate <= 1.1));
    }

    [Fact]
    public void FlushDevolveOTrechoEmAndamento_SemEsperarOSilencio()
    {
        var vad = new VadSegmenter(Rate);
        Assert.Empty(vad.Feed(Tone(0.5, amplitude: 0.08)));   // ainda falando: nada fechou

        var pending = vad.Flush();

        Assert.NotNull(pending);
        Assert.InRange(pending!.Length / (double)Rate, 0.45, 0.7);
        Assert.False(vad.IsSpeaking);
        Assert.Null(vad.Flush());   // nada mais pendente
    }

    [Fact]
    public void FlushIgnoraBlipCurtoESilencio()
    {
        var vad = new VadSegmenter(Rate);
        vad.Feed(Silence(0.5));
        Assert.Null(vad.Flush());

        vad.Feed(Tone(0.05));
        Assert.Null(vad.Flush());
    }
}
