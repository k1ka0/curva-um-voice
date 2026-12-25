using iRacingAssist.Core.Analysis;

namespace iRacingAssist.Telemetry;

public sealed record IbtImportResult(
    int Laps,
    int ValidLaps,
    double? BestLapSec,
    double? IdealLapSec,
    double? AverageFuelPerLap,
    string TrackName,
    string CarName,
    string Summary,
    string Markdown,
    IReadOnlyList<LapRecord> LapRecords);

/// <summary>Importa um arquivo .ibt: le os quadros, monta as voltas e o relatorio da sessao.</summary>
public static class IbtImporter
{
    public static IbtImportResult Import(string path)
    {
        using var file = IbtFile.Open(path);
        var recorder = new LapRecorder(file.SectorStartPcts);
        foreach (var snapshot in file.Snapshots())
        {
            recorder.Observe(snapshot);
        }

        var laps = recorder.Laps;
        var report = SessionReport.Build(file.TrackName, file.CarName, file.SessionKind, laps);
        return new IbtImportResult(laps.Count, report.ValidLaps, report.BestLapSec, report.IdealLapSec,
            report.AverageFuelPerLap, file.TrackName, file.CarName, report.VoiceSummary, report.Markdown, laps);
    }
}
