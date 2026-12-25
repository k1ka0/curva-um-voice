using iRacingAssist.Core.Analysis;

namespace iRacingAssist.Tests;

public class PerformanceAnalyzerTests
{
    private static readonly double[] Sectors = { 0.0, 0.3333, 0.6667 };

    private static LapRecord Lap(int number, double[] sectorTimes, Func<int, double>? speed = null,
        Func<int, double>? brake = null, Func<int, double>? throttle = null, double trackKm = 4.309, bool valid = true)
    {
        var points = new LapPoint[101];
        for (var pct = 0; pct <= 100; pct++)
        {
            points[pct] = new LapPoint(pct,
                speed?.Invoke(pct) ?? 150,
                throttle?.Invoke(pct) ?? (pct > 50 ? 0.95 : 0.2),
                brake?.Invoke(pct) ?? 0,
                4,
                pct * 0.92);
        }

        return new LapRecord
        {
            LapNumber = number,
            LapTimeSec = sectorTimes.Sum(),
            Valid = valid,
            Points = points,
            SectorTimesSec = sectorTimes,
            SectorStarts = Sectors,
            TrackLengthKm = trackKm,
        };
    }

    [Fact]
    public void ApontaOSetorPiorEOFinalDaFreada()
    {
        var best = Lap(1, new[] { 30.0, 30.0, 30.0 }, brake: pct => pct is >= 58 and <= 62 ? 0.5 : 0);
        var slower = Lap(2, new[] { 30.0, 30.4, 30.0 },
            speed: pct => pct == 60 ? 140 : 150,
            brake: pct => pct is >= 52 and <= 56 ? 0.5 : 0,
            throttle: pct => pct > 64 ? 0.95 : 0.1);

        var cmp = DrivingPerformanceAnalyzer.Compare(best, slower);

        Assert.Equal(2, cmp.WorstSector);
        Assert.Equal(0.4, cmp.WorstSectorDeltaSec, 3);
        Assert.Equal(60, cmp.WorstPointPct);
        Assert.Equal(10, cmp.WorstPointSpeedLossKmh);
        Assert.NotNull(cmp.BrakeEarlierMeters);
        Assert.True(cmp.BrakeEarlierMeters > 20, "devia comecar a frear antes da melhor volta");
        Assert.Equal(3, cmp.Sectors.Length);
    }

    [Fact]
    public void VoltaIgual_NaoApontaPerda()
    {
        var best = Lap(1, new[] { 30.0, 30.0, 30.0 });

        var cmp = DrivingPerformanceAnalyzer.Compare(best, Lap(2, new[] { 30.0, 30.0, 30.0 }));

        Assert.Null(cmp.WorstSector);
        Assert.Null(cmp.WorstPointPct);
        Assert.Equal(0, cmp.DeltaSec, 3);
    }

    [Fact]
    public void VoltaIdeal_SomaOsMelhoresSetores()
    {
        var laps = new[]
        {
            Lap(1, new[] { 30.0, 31.0, 30.0 }),
            Lap(2, new[] { 29.5, 30.0, 30.5 }),
            Lap(3, new[] { 31.0, 30.0, 29.0 }),
        };

        var ideal = DrivingPerformanceAnalyzer.IdealLap(laps);

        Assert.True(ideal.HasData);
        Assert.Equal(new[] { 29.5, 30.0, 29.0 }, ideal.BestSectorsSec);
        Assert.Equal(88.5, ideal.IdealTimeSec, 3);
        Assert.Equal(new[] { 2, 2, 3 }, ideal.BestSectorFromLap);
    }

    [Fact]
    public void VoltaInvalida_NaoEntraNaIdeal()
    {
        var laps = new[]
        {
            Lap(1, new[] { 30.0, 30.0, 30.0 }),
            Lap(2, new[] { 10.0, 10.0, 10.0 }, valid: false),
        };

        var ideal = DrivingPerformanceAnalyzer.IdealLap(laps);

        Assert.Equal(90.0, ideal.IdealTimeSec, 3);
    }

    [Fact]
    public void SemSetores_NaoHaVoltaIdeal()
    {
        var lap = Lap(1, Array.Empty<double>()) with { SectorTimesSec = Array.Empty<double>() };

        Assert.False(DrivingPerformanceAnalyzer.IdealLap(new[] { lap }).HasData);
    }

    [Fact]
    public void SetorQueCostumaPerderMais()
    {
        var best = Lap(1, new[] { 30.0, 30.0, 30.0 });
        var laps = new[]
        {
            best,
            Lap(2, new[] { 30.1, 30.6, 30.0 }),
            Lap(3, new[] { 30.0, 30.8, 30.1 }),
        };

        Assert.Equal(2, DrivingPerformanceAnalyzer.UsualWorstSector(laps, best));
    }

    [Fact]
    public void MelhorVoltaValida()
    {
        var laps = new[]
        {
            Lap(1, new[] { 30.0, 30.0, 30.0 }),
            Lap(2, new[] { 20.0, 20.0, 20.0 }, valid: false),
            Lap(3, new[] { 29.0, 29.0, 29.0 }),
        };

        Assert.Equal(3, DrivingPerformanceAnalyzer.BestValid(laps)!.LapNumber);
    }
}
