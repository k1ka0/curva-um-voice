using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Tests;

public class SessionReportTests
{
    private static LapRecord Lap(int number, double[] sectors, bool valid = true, double? fuel = 2.4)
    {
        var points = new LapPoint[101];
        for (var pct = 0; pct <= 100; pct++)
        {
            points[pct] = new LapPoint(pct, 150, 0.5, 0, 4, pct * 0.9);
        }

        return new LapRecord
        {
            LapNumber = number,
            LapTimeSec = sectors.Sum(),
            Valid = valid,
            FuelUsedLiters = fuel,
            Points = points,
            SectorTimesSec = sectors,
            SectorStarts = new[] { 0.0, 0.3333, 0.6667 },
            TrackLengthKm = 4.309,
        };
    }

    [Fact]
    public void ResumoFaladoEMarkdown()
    {
        var laps = new[]
        {
            Lap(1, new[] { 30.0, 31.0, 30.0 }),
            Lap(2, new[] { 29.5, 30.5, 29.5 }),
            Lap(3, new[] { 30.0, 30.0, 30.0 }, valid: false),
        };

        var report = SessionReport.Build("Autódromo José Carlos Pace", "Ferrari 488 GT3", SessionKind.Race, laps);

        Assert.Equal(3, report.Laps);
        Assert.Equal(2, report.ValidLaps);
        Assert.Equal(89.5, report.BestLapSec!.Value, 3);
        Assert.Equal(89.5, report.IdealLapSec!.Value, 3);
        Assert.Equal(2.4, report.AverageFuelPerLap!.Value, 3);
        Assert.Contains("Melhor volta", report.VoiceSummary);
        Assert.Contains("Volta ideal", report.VoiceSummary);
        Assert.Contains("| Volta | Tempo |", report.Markdown);
        Assert.Contains("Autódromo José Carlos Pace", report.Markdown);
        Assert.Contains("válidas: 2", report.Markdown);
    }

    [Fact]
    public void SemVoltas_PedeParaRodar()
    {
        var report = SessionReport.Build("Interlagos", "Carro", SessionKind.Practice, Array.Empty<LapRecord>());

        Assert.Equal(0, report.Laps);
        Assert.Contains("Ainda não tenho voltas", report.VoiceSummary);
    }
}
