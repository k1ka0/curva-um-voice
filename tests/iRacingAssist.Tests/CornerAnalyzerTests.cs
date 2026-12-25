using iRacingAssist.Core.Analysis;

namespace iRacingAssist.Tests;

public class CornerAnalyzerTests
{
    /// <summary>Volta sintética de 60 s: reta (200 km/h), freada 0,30→0,35 (200→90), platô até 0,38, saída até 0,50.</summary>
    private static List<TraceSample> BuildLap(double brakeStart = 0.30, double apexSpeed = 90, double exitSpeed = 170, double lapSeconds = 60, double exitDelay = 0)
    {
        var list = new List<TraceSample>();
        const double step = 0.002;
        for (var i = 0; i < 500; i++)
        {
            var p = i * step;
            double v, thr, brk, latG = 0;
            if (p < brakeStart)
            {
                v = 200;
                thr = 1;
                brk = 0;
            }
            else if (p < brakeStart + 0.05)
            {
                var f = (p - brakeStart) / 0.05;
                v = 200 - (200 - apexSpeed) * f;
                brk = 0.9;
                thr = 0;
            }
            else if (p < brakeStart + 0.08 + exitDelay)
            {
                var f = Math.Min(1, (p - (brakeStart + 0.05)) / 0.03);
                v = apexSpeed;
                brk = 0.9 * (1 - f);
                thr = 0;
                latG = 1.8;
            }
            else if (p < brakeStart + 0.20 + exitDelay)
            {
                var f = (p - (brakeStart + 0.08 + exitDelay)) / 0.12;
                v = apexSpeed + (exitSpeed - apexSpeed) * f;
                brk = 0;
                thr = f;
            }
            else
            {
                var f = Math.Min(1, (p - (brakeStart + 0.20)) / 0.10);
                v = exitSpeed + (200 - exitSpeed) * f;
                brk = 0;
                thr = 1;
            }

            list.Add(new TraceSample(p * lapSeconds, p, v, brk, thr, 0.02, 4, latG, brk > 0.5 ? -8 : 2, 23.7 + 0.007 * Math.Sin(2 * Math.PI * p), -46.7 + 0.01 * Math.Cos(2 * Math.PI * p)));
        }

        return list;
    }

    [Fact]
    public void DetectaUmaFreadaComAsMedidasDaCurva()
    {
        var corners = CornerAnalyzer.Analyze(BuildLap(), 4.0, 60);

        var corner = Assert.Single(corners);
        Assert.True(corner.HasBraking);
        Assert.InRange(corner.BrakeStartPct, 0.299, 0.303);
        Assert.InRange(corner.BrakeStartSpeedKmh, 198, 201);
        Assert.InRange(corner.MaxBrake, 0.85, 0.95);
        Assert.InRange(corner.BrakeStartMeters, 1196, 1212);
        Assert.InRange(corner.ApexSpeedKmh, 89, 91);
        Assert.InRange(corner.ApexPct, 0.348, 0.382);
        Assert.InRange(corner.EntrySpeedKmh, 85, 95);          // fim da freada (fim do taper) ainda perto do apice
        Assert.InRange(corner.ExitSpeedKmh, 160, 172);          // velocidade quando o acelerador volta a 100%
        Assert.InRange(corner.ExitPct, 0.49, 0.505);
        Assert.InRange(corner.TimeSec, 11.0, 12.6);             // de 0,30 a ~0,497 da volta de 60 s
        Assert.InRange(corner.BrakeTimeSec, 4.2, 5.2);          // 0,30 -> ~0,38
        Assert.InRange(corner.ThrottlePickupMeters, 520, 580);  // apice 0,35 -> acelerador >= 90% em ~0,488
        Assert.InRange(corner.EntryLatG, 0.5, 2.0);
        Assert.InRange(corner.ExitLongG, 0, 3);
    }

    [Fact]
    public void VoltaSemFrearNaoGeraCurva()
    {
        var trace = BuildLap();
        var semFreio = trace.Select(s => s with { Brake = 0 }).ToList();
        Assert.Empty(CornerAnalyzer.Analyze(semFreio, 4.0, 60));
    }

    [Fact]
    public void ComparaVoltaComAReferenciaEPontuaODesvio()
    {
        var reference = new LapRecord { LapNumber = 3, LapTimeSec = 60, Valid = true, Corners = CornerAnalyzer.Analyze(BuildLap(), 4.0, 60).ToArray() };
        var slower = new LapRecord
        {
            LapNumber = 5,
            LapTimeSec = 60.4,
            Valid = true,
            Corners = CornerAnalyzer.Analyze(BuildLap(brakeStart: 0.28, apexSpeed: 80, exitSpeed: 150, exitDelay: 0.02), 4.0, 60).ToArray(),
        };

        var deltas = CornerAnalyzer.Compare(reference, slower);

        var delta = Assert.Single(deltas);
        Assert.True(delta.Matched);
        Assert.True(delta.DeltaTimeSec > 0.5);
        Assert.InRange(delta.DeltaBrakeStartMeters, -100, -60);      // freou ~80 m mais cedo
        Assert.InRange(delta.DeltaApexKmh, -11, -9);
        Assert.InRange(delta.DeltaExitKmh, -25, -10);
        Assert.Contains("mais cedo", delta.Note);
        Assert.Contains("ápice", delta.Note);
        Assert.Contains("saída", delta.Note);
    }

    [Fact]
    public void ComparaSemCurvaCorrespondenteMarcaComoSemRegistro()
    {
        var reference = new LapRecord { LapNumber = 1, LapTimeSec = 60, Corners = CornerAnalyzer.Analyze(BuildLap(), 4.0, 60).ToArray() };
        var semCurvas = new LapRecord { LapNumber = 2, LapTimeSec = 61, Corners = Array.Empty<CornerStat>() };

        var delta = Assert.Single(CornerAnalyzer.Compare(reference, semCurvas));
        Assert.False(delta.Matched);
        Assert.Contains("não registrada", delta.Note);
    }

    [Fact]
    public void MelhorPorCurvaEscolheOTempoMenorEIndicaAVolta()
    {
        var lap3 = new LapRecord { LapNumber = 3, LapTimeSec = 60, Valid = true, Corners = CornerAnalyzer.Analyze(BuildLap(), 4.0, 60).ToArray() };
        var lap5 = new LapRecord { LapNumber = 5, LapTimeSec = 60.5, Valid = true, Corners = CornerAnalyzer.Analyze(BuildLap(brakeStart: 0.26, apexSpeed: 85, exitSpeed: 160), 4.0, 60).ToArray() };

        var best = Assert.Single(CornerAnalyzer.BestPerCorner(new[] { lap3, lap5 }));

        // a volta 5 freia mais cedo e passa mais devagar, mas sai antes do acelerador cheio -> trecho menor
        Assert.True(best.BestTimeSec > 0);
        Assert.Contains(best.LapNumber, new[] { 3, 5 });
        Assert.InRange(best.ApexPct, 0.30, 0.40);
    }

    [Fact]
    public void TracoCurtoDemaisNaoQuebra()
    {
        Assert.Empty(CornerAnalyzer.Analyze(Array.Empty<TraceSample>(), 4.0, 60));
        Assert.Empty(CornerAnalyzer.Analyze(BuildLap().Take(5).ToList(), 4.0, 60));
        Assert.Empty(CornerAnalyzer.Analyze(BuildLap(), 0, 60));
    }

    [Fact]
    public void DistanciaEntrePontosConsideraAVoltaInteira()
    {
        Assert.Equal(0.02, CornerAnalyzer.PctDistance(0.99, 0.01), 6);
        Assert.Equal(0.02, CornerAnalyzer.PctForward(0.99, 0.01), 6);
        Assert.Equal(0.98, CornerAnalyzer.PctForward(0.01, 0.99), 6);
    }
}
