using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Telemetry;
using iRacingAssist.History;

namespace iRacingAssist.Tests;

public class CornerHistoryTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"hist-corner-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        try { File.Delete(_file); } catch (IOException) { }
    }

    /// <summary>Volta sintética com uma freada (0,30→0,35) e um apice em 90 km/h; o traco fica reduzido no gravador.</summary>
    private static LapRecord Lap(int number, double lapSeconds = 60, double brakeStart = 0.30, double apexSpeed = 90, double exitSpeed = 170)
    {
        var trace = new List<TraceSample>();
        for (var i = 0; i < 400; i++)
        {
            var p = i * 0.0025;
            double v, thr, brk;
            if (p < brakeStart) { v = 200; thr = 1; brk = 0; }
            else if (p < brakeStart + 0.05) { v = 200 - (200 - apexSpeed) * ((p - brakeStart) / 0.05); thr = 0; brk = 0.9; }
            else if (p < brakeStart + 0.08) { v = apexSpeed; thr = 0; brk = Math.Max(0, 0.9 * (1 - (p - (brakeStart + 0.05)) / 0.03)); }
            else if (p < brakeStart + 0.20) { var f = (p - (brakeStart + 0.08)) / 0.12; v = apexSpeed + (exitSpeed - apexSpeed) * f; thr = f; brk = 0; }
            else { v = Math.Min(200, exitSpeed + (200 - exitSpeed) * ((p - (brakeStart + 0.20)) / 0.10)); thr = 1; brk = 0; }
            trace.Add(new TraceSample(p * lapSeconds, p, v, brk, thr, 0.02, 4, 1.2, -4, -34.007 + 0.004 * Math.Sin(2 * Math.PI * p), 150.73 + 0.006 * Math.Cos(2 * Math.PI * p)));
        }

        return new LapRecord
        {
            LapNumber = number,
            LapTimeSec = lapSeconds,
            Valid = true,
            FuelUsedLiters = 2.4,
            TrackLengthKm = 4.0,
            Points = Array.Empty<LapPoint>(),
            SectorTimesSec = new[] { lapSeconds / 3, lapSeconds / 3, lapSeconds / 3 },
            SectorStarts = new[] { 0.0, 0.3333, 0.6667 },
            Trace = trace.ToArray(),
            Corners = CornerAnalyzer.Analyze(trace, 4.0, lapSeconds).ToArray(),
        };
    }

    [Fact]
    public void SalvaCurvasETracoELeDeVolta()
    {
        var lap = Lap(1);
        using var store = new LapHistoryStore(_file);
        var session = store.StartSession(DateTimeOffset.Now, "Oran Park Raceway", "Ray Formula 1600", "Practice", "IRacing");
        store.SaveLap(session, lap);
        store.EndSession(session, DateTimeOffset.Now, 1, lap.LapTimeSec);

        var loaded = Assert.Single(store.LoadSessionLaps(session));
        Assert.Equal(lap.Trace.Length, loaded.Trace.Length);
        Assert.Equal(lap.Corners.Length, loaded.Corners.Length);
        Assert.Equal(lap.Corners[0].BrakeStartMeters, loaded.Corners[0].BrakeStartMeters, 3);
        Assert.Equal(lap.Corners[0].ApexSpeedKmh, loaded.Corners[0].ApexSpeedKmh, 3);
        Assert.Equal(loaded.Corners.Select(c => c.Index), Enumerable.Range(1, loaded.Corners.Length));
        Assert.True(loaded.HasTrace);
        Assert.Equal(lap.Trace[0].LatDeg, loaded.Trace[0].LatDeg, 6);
        Assert.Equal(lap.Trace[^1].SpeedKmh, loaded.Trace[^1].SpeedKmh, 3);
        Assert.Equal(lap.SectorTimesSec, loaded.SectorTimesSec);
    }

    [Fact]
    public void ListaSessoesMaisRecentePrimeiroComResumo()
    {
        using var store = new LapHistoryStore(_file);
        var old = store.StartSession(DateTimeOffset.Now.AddDays(-2), "Interlagos", "Ferrari 488 GT3", "Race", "IRacing");
        store.SaveLap(old, new LapRecord { LapNumber = 1, LapTimeSec = 60.5, Valid = true });
        var recent = store.StartSession(DateTimeOffset.Now, "Oran Park Raceway", "Ray Formula 1600", "Practice", "Demo");
        store.SaveLap(recent, Lap(1, 71.8, brakeStart: 0.30));
        store.SaveLap(recent, Lap(2, 71.2, brakeStart: 0.30));
        store.SaveLap(recent, new LapRecord { LapNumber = 3, LapTimeSec = 0, Valid = false });   // volta incompleta ignorada no resumo

        var list = store.ListSessions();
        Assert.Equal(2, list.Count);
        Assert.Equal("Oran Park Raceway", list[0].Track);
        Assert.Equal(2, list[0].Laps);
        Assert.Equal(71.2, list[0].BestLapSec!.Value, 3);
        Assert.True(list[0].HasCorners);
        Assert.Equal("Demo", list[0].SimMode);
        Assert.Equal("Interlagos", list[1].Track);
        Assert.False(list[1].HasCorners);
    }

    [Fact]
    public void SessaoSemCurvasAntigasContinuaAbrindo()
    {
        using var store = new LapHistoryStore(_file);
        var old = store.StartSession(DateTimeOffset.Now, "Interlagos", "Ferrari 488 GT3", "Race", "IRacing");
        store.SaveLap(old, new LapRecord { LapNumber = 1, LapTimeSec = 90, Valid = true, SectorTimesSec = new[] { 30.0, 30.0, 30.0 } });

        var loaded = Assert.Single(store.LoadSessionLaps(old));
        Assert.Empty(loaded.Trace);
        Assert.Empty(loaded.Corners);
        Assert.False(loaded.HasTrace);
    }

    [Fact]
    public void RelatorioMarkdownTemSecoesETabelas()
    {
        var reference = Lap(6, 60.0);
        var compare = Lap(2, 61.5, brakeStart: 0.28, apexSpeed: 80, exitSpeed: 150);
        var started = new DateTimeOffset(2026, 12, 25, 14, 32, 0, TimeSpan.FromHours(-3));

        var md = CornerReportBuilder.BuildMarkdown("Oran Park Raceway", "Ray Formula 1600", SessionKind.Practice, started,
            new[] { reference, compare, Lap(4, 60.4) }, reference, compare);

        Assert.Contains("# Relatório pós-corrida — Oran Park Raceway", md);
        Assert.Contains("- Evento: Treino", md);
        Assert.Contains("- Carro: Ray Formula 1600", md);
        Assert.Contains("Melhor volta:", md);
        Assert.Contains("## Melhores tempos por trecho", md);
        Assert.Contains("| C1 |", md);
        Assert.Contains("## Volta 2", md);
        Assert.Contains("comparada com a volta 6", md);
        Assert.Contains("## Onde melhorar (por tempo perdido)", md);
        Assert.Contains("**C1**", md);
        Assert.Contains("mais cedo", md);
    }

    [Fact]
    public void RelatorioSemVoltasOuSemCurvasExplicaOMotivo()
    {
        var started = DateTimeOffset.Now;
        var empty = CornerReportBuilder.BuildMarkdown("Interlagos", "Ferrari", SessionKind.Race, started, Array.Empty<LapRecord>());
        Assert.Contains("Nenhuma volta completa gravada", empty);

        var semTraco = CornerReportBuilder.BuildMarkdown("Interlagos", "Ferrari", SessionKind.Race, started,
            new[] { new LapRecord { LapNumber = 1, LapTimeSec = 90, Valid = true } });
        Assert.Contains("sem o traço detalhado", semTraco);
    }

    [Fact]
    public void NomeDaSessaoTemEventoPistaCarroEData()
    {
        var name = CornerReportBuilder.SessionName("Oran Park Raceway", "Ray Formula 1600", SessionKind.Practice,
            new DateTimeOffset(2026, 12, 25, 14, 32, 0, TimeSpan.FromHours(-3)));
        Assert.Equal("Treino — Oran Park Raceway — Ray Formula 1600 — 25/12 14:32", name);
    }

    private static TelemetrySnapshot Snap(int lap, double pct, double t, double? lastLap) =>
        TestData.Race(lap: lap) with
        {
            Lap = lap,
            LapDistPct = pct,
            LapCurrentSec = t,
            LapLastSec = lastLap ?? -1,
            SpeedKmh = pct < 0.30 ? 200 : pct < 0.35 ? 200 - 1100 * (pct - 0.30) : pct < 0.38 ? 90 : Math.Min(200, 90 + 900 * (pct - 0.38)),
            Brake = pct is >= 0.30 and < 0.35 ? 0.9 : pct is >= 0.35 and < 0.38 ? Math.Max(0, 0.9 * (1 - (pct - 0.35) / 0.03)) : 0.0,
            Throttle = pct < 0.30 ? 1 : pct < 0.38 ? 0 : pct < 0.50 ? (pct - 0.38) / 0.12 : 1,
            Gear = 4,
            OnTrack = true,
            OnPitRoad = false,
            InGarage = false,
            TrackLengthKm = 4.0,
            SteeringRad = 0.05 * Math.Sin(2 * Math.PI * pct * 4),
            LatAccel = 1.5,
            LongAccel = -2.0,
            Lat = -34.0 + 0.004 * Math.Sin(2 * Math.PI * pct),
            Lon = 150.73 + 0.006 * Math.Cos(2 * Math.PI * pct),
            SectorStartPcts = new[] { 0.0, 0.3333, 0.6667 },
        };

    [Fact]
    public void GravadorGuardaTracoECurvasDaVolta()
    {
        var recorder = new LapRecorder(new[] { 0.0, 0.3333, 0.6667 });
        LapRecord? completed = null;
        recorder.LapCompleted += l => completed = l;

        for (var pct = 0.0; pct < 1.0; pct += 0.005)
        {
            recorder.Observe(Snap(1, pct, pct * 60, null));
        }

        recorder.Observe(Snap(2, 0.0, 0, 60));

        Assert.NotNull(completed);
        var lap = completed!;
        Assert.True(lap.HasTrace);
        Assert.InRange(lap.Trace.Length, 190, LapRecorder.MaxTracePoints);
        var corner = Assert.Single(lap.Corners);
        Assert.InRange(corner.BrakeStartPct, 0.29, 0.31);
        Assert.InRange(corner.ApexSpeedKmh, 85, 95);
        Assert.Equal(-34.0, lap.Trace[0].LatDeg, 2);
    }
}
