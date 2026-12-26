using iRacingAssist.Core.Analysis;

namespace iRacingAssist.Tests;

/// <summary>Comparacao de duas voltas por distancia (tracado/delta por pedal).</summary>
public class LapTraceComparerTests
{
    /// <summary>
    /// Volta sintetica de 0 a 100% com samples a cada 0,5%: throttle cheio, exceto:
    /// freada (brake 1, throttle 0) entre 20-24%; parcial (throttle 0,5) entre 30-34%; sem pedal entre 40-44%.
    /// O tempo cresce linear ate 40% e, a partir dali, soma <paramref name="extraSec"/> (trecho lento).
    /// </summary>
    private static TraceSample[] Trace(double lapSec = 90.0, double extraSec = 0.0, double extraFrom = 0.40, double extraTo = 0.50)
    {
        var list = new List<TraceSample>();
        for (var i = 0; i <= 200; i++)
        {
            var pct = i / 200.0;
            var time = lapSec * pct;
            if (pct > extraFrom)
            {
                var f = Math.Clamp((pct - extraFrom) / (extraTo - extraFrom), 0, 1);
                time += extraSec * f;
            }

            double throttle = 1.0, brake = 0.0;
            if (pct is >= 0.20 and < 0.24) { throttle = 0.0; brake = 1.0; }
            else if (pct is >= 0.30 and < 0.34) { throttle = 0.50; }
            else if (pct is >= 0.40 and < 0.44) { throttle = 0.0; }

            list.Add(new TraceSample(
                TimeSec: time,
                Pct: pct,
                SpeedKmh: 200 - 60 * Math.Abs(pct - 0.22) * 4,
                Brake: brake,
                Throttle: throttle,
                SteerRad: 0,
                Gear: 5,
                LatG: 0,
                LongG: 0,
                LatDeg: -23.7 + 0.01 * Math.Sin(pct * Math.PI * 2),
                LonDeg: -46.7 + 0.01 * Math.Cos(pct * Math.PI * 2)));
        }

        return list.ToArray();
    }

    [Theory]
    [InlineData(1.0, 0.0, PedalState.Accelerating)]
    [InlineData(0.5, 0.0, PedalState.Partial)]
    [InlineData(0.1, 0.0, PedalState.Coasting)]
    [InlineData(0.9, 0.3, PedalState.Braking)]
    [InlineData(0.0, 1.0, PedalState.Braking)]
    public void ClassificaOPedal(double throttle, double brake, PedalState expected)
    {
        Assert.Equal(expected, LapTraceComparer.Classify(throttle, brake));
    }

    [Fact]
    public void ComparaDuasVoltasPorDistancia()
    {
        var baseTrace = Trace(lapSec: 90.0, extraSec: 0);
        var slowTrace = Trace(lapSec: 90.0, extraSec: 0.5);   // perdeu 0,5 s entre 40% e 50%

        var cmp = LapTraceComparer.Compare(baseTrace, slowTrace);

        Assert.True(cmp.Available);
        Assert.Equal(200, cmp.Buckets.Count);
        Assert.InRange(cmp.Buckets.First(b => b.Pct > 0.35).DeltaSec, -0.01, 0.01);
        Assert.InRange(cmp.Buckets.First(b => b.Pct > 0.55).DeltaSec, 0.48, 0.52);
        Assert.InRange(cmp.TotalDeltaSec, 0.48, 0.52);
        Assert.InRange(cmp.WorstDeltaSec, 0.01, 0.20);
        Assert.InRange(cmp.WorstDeltaPct, 0.38, 0.52);
        Assert.Contains("+0,50 s", cmp.Summary);
        Assert.Contains("maior perda", cmp.Summary);

        // pedal classificado em cada volta
        var braking = cmp.Buckets.First(b => b.Pct is > 0.20 and < 0.24);
        Assert.Equal(PedalState.Braking, braking.PedalBase);
        var coast = cmp.Buckets.First(b => b.Pct is > 0.40 and < 0.44);
        Assert.Equal(PedalState.Coasting, coast.PedalBase);
        Assert.Equal(PedalState.Coasting, coast.PedalCompare);
        var partial = cmp.Buckets.First(b => b.Pct is > 0.30 and < 0.34);
        Assert.Equal(PedalState.Partial, partial.PedalBase);
        var full = cmp.Buckets.First(b => b.Pct is > 0.60 and < 0.65);
        Assert.Equal(PedalState.Accelerating, full.PedalBase);
    }

    [Fact]
    public void VoltaMaisRapidaDaGanhoNegativo()
    {
        var cmp = LapTraceComparer.Compare(Trace(extraSec: 0.4), Trace(extraSec: 0));

        Assert.True(cmp.Available);
        Assert.True(cmp.TotalDeltaSec < -0.3);
        Assert.Contains("−", cmp.Summary);
        Assert.True(cmp.BestDeltaSec < -0.005);
    }

    [Fact]
    public void VoltasIguaisDaoDeltaZero()
    {
        var cmp = LapTraceComparer.Compare(Trace(), Trace());

        Assert.True(cmp.Available);
        Assert.InRange(cmp.TotalDeltaSec, -1e-6, 1e-6);
        Assert.InRange(cmp.WorstDeltaSec, -1e-6, 1e-6);
        Assert.InRange(cmp.BestDeltaSec, -1e-6, 1e-6);
    }

    [Fact]
    public void SemTracoSuficienteFicaIndisponivel()
    {
        var cmp = LapTraceComparer.Compare(Trace(), Array.Empty<TraceSample>());
        Assert.False(cmp.Available);
        Assert.Contains("traço detalhado", cmp.UnavailableReason);

        var shortTrace = Trace().Take(10).ToArray();
        Assert.False(LapTraceComparer.Compare(shortTrace, Trace()).Available);
    }
}
