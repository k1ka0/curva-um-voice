using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Tests;

public class LapRecorderTests
{
    private static readonly double[] Sectors = { 0.0, 0.3333, 0.6667 };
    private const double LapTime = 92.5;

    private static TelemetrySnapshot Snap(int lap, double pct, double t, double fuel, double? lastLap = null, bool pit = false) =>
        TestData.Race(lap: lap) with
        {
            Lap = lap,
            LapDistPct = pct,
            LapCurrentSec = t,
            LapLastSec = lastLap ?? -1,
            FuelLiters = fuel,
            SpeedKmh = 180 - 80 * Math.Abs(pct - 0.5),
            Throttle = pct < 0.5 ? 0.3 : 0.95,
            Brake = pct is > 0.45 and < 0.5 ? 0.6 : 0.0,
            Gear = 4,
            OnPitRoad = pit,
            TrackLengthKm = 4.309,
            SectorStartPcts = Sectors,
        };

    private static (LapRecorder Recorder, List<LapRecord> Completed) RunLaps(int laps)
    {
        var recorder = new LapRecorder(Sectors);
        var completed = new List<LapRecord>();
        recorder.LapCompleted += l => completed.Add(l);

        for (var lap = 1; lap <= laps; lap++)
        {
            var first = true;
            for (var pct = 0.0; pct < 1.0; pct += 0.005)
            {
                var fuel = 30 - (lap - 1) * 2.4 - pct * 2.4;
                recorder.Observe(Snap(lap, pct, pct * LapTime, fuel, lastLap: first && lap > 1 ? LapTime : null));
                first = false;
            }
        }

        recorder.Observe(Snap(laps + 1, 0.0, 0, 30 - laps * 2.4, lastLap: LapTime));
        return (recorder, completed);
    }

    [Fact]
    public void FechaAVoltaComPerfilDe101PontosESetores()
    {
        var (recorder, completed) = RunLaps(1);

        var lap = Assert.Single(completed);
        Assert.Equal(1, lap.LapNumber);
        Assert.Equal(LapTime, lap.LapTimeSec, 3);
        Assert.True(lap.Valid);
        Assert.Equal(101, lap.Points.Length);
        Assert.Equal(3, lap.SectorTimesSec.Length);
        Assert.Equal(LapTime, lap.SectorTimesSec.Sum(), 3);
        Assert.InRange(lap.SectorTimesSec[0], LapTime / 3 - 1.5, LapTime / 3 + 1.5);
        Assert.Equal(2.4, lap.FuelUsedLiters!.Value, 2);
        Assert.Equal(101, recorder.Laps.First().Points.Length);
        Assert.NotNull(recorder.Laps.First().Point(50));
    }

    [Fact]
    public void PassarNaRuaDeBox_InvalidaAVolta()
    {
        var recorder = new LapRecorder(Sectors);
        for (var pct = 0.0; pct < 1.0; pct += 0.01)
        {
            recorder.Observe(Snap(1, pct, pct * LapTime, 20, pit: pct > 0.4 && pct < 0.45));
        }

        var lap = recorder.Observe(Snap(2, 0.0, 0, 20, lastLap: LapTime));

        Assert.NotNull(lap);
        Assert.False(lap!.Valid);
    }

    [Fact]
    public void VoltaComecadaNoMeio_Invalida()
    {
        var recorder = new LapRecorder(Sectors);
        for (var pct = 0.4; pct < 1.0; pct += 0.01)
        {
            recorder.Observe(Snap(1, pct, pct * LapTime, 20));
        }

        var lap = recorder.Observe(Snap(2, 0.0, 0, 20, lastLap: LapTime));

        Assert.NotNull(lap);
        Assert.False(lap!.Valid);
    }

    [Fact]
    public void TempoOficialZero_NaoFechaVolta()
    {
        var recorder = new LapRecorder(Sectors);
        for (var pct = 0.0; pct < 1.0; pct += 0.01) recorder.Observe(Snap(1, pct, pct * LapTime, 20));

        Assert.Null(recorder.Observe(Snap(2, 0.0, 0, 20, lastLap: 0)));
    }

    [Fact]
    public void SemConexao_NaoGrava()
    {
        var recorder = new LapRecorder(Sectors);
        var snapshot = new TelemetrySnapshot { Mode = SourceMode.Disconnected };

        Assert.Null(recorder.Observe(snapshot));
        Assert.Empty(recorder.Laps);
    }

    [Fact]
    public void DuasVoltasSeguidas_GuardamAmbas()
    {
        var (recorder, completed) = RunLaps(2);

        Assert.Equal(2, completed.Count);
        Assert.Equal(2, recorder.Laps.Count);
        Assert.Equal(2, recorder.Laps[1].LapNumber);
        Assert.Equal(2.4, recorder.Laps[1].FuelUsedLiters!.Value, 2);
    }
}
