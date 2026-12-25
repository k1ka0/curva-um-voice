using System.Globalization;
using System.Text;
using iRacingAssist.Core.Formatting;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Analysis;

/// <summary>Relatorio de fim de stint: resumo falado + relatorio em markdown.</summary>
public sealed record SessionReport
{
    public int Laps { get; init; }
    public int ValidLaps { get; init; }
    public double? BestLapSec { get; init; }
    public double? IdealLapSec { get; init; }
    public double? AverageFuelPerLap { get; init; }
    public int? UsualWorstSector { get; init; }
    public string VoiceSummary { get; init; } = "";
    public string Markdown { get; init; } = "";

    private static readonly CultureInfo PtBr = RaceFormat.PtBr;

    public static SessionReport Build(string track, string car, SessionKind kind, IReadOnlyList<LapRecord> laps)
    {
        var withTime = laps.Where(l => l.LapTimeSec > 0).ToList();
        if (withTime.Count == 0)
        {
            const string empty = "Ainda não tenho voltas gravadas nesta sessão.";
            var emptyReport = "# Relatório — " + track + Environment.NewLine + Environment.NewLine + empty + Environment.NewLine;
            return new SessionReport { Laps = 0, VoiceSummary = empty, Markdown = emptyReport };
        }

        var valid = withTime.Where(l => l.Valid).ToList();
        var best = DrivingPerformanceAnalyzer.BestValid(withTime);
        var ideal = DrivingPerformanceAnalyzer.IdealLap(withTime);
        var fuelLaps = valid.Where(l => l.FuelUsedLiters is > 0.01).ToList();
        var averageFuel = fuelLaps.Count > 0 ? fuelLaps.Average(l => l.FuelUsedLiters!.Value) : (double?)null;
        var usualWorst = ideal.HasData && best is not null ? DrivingPerformanceAnalyzer.UsualWorstSector(valid, best) : null;

        var voice = new StringBuilder();
        voice.Append($"{withTime.Count} volta{(withTime.Count == 1 ? "" : "s")} registrada{(withTime.Count == 1 ? "" : "s")}.");
        if (best is not null) voice.Append($" Melhor volta: {RaceFormat.LapTime(best.LapTimeSec)}.");
        if (ideal.HasData) voice.Append($" Volta ideal: {RaceFormat.LapTime(ideal.IdealTimeSec)}.");
        if (averageFuel is { } avg) voice.Append($" Consumo médio de {RaceFormat.Liters(avg, "0.00")} por volta.");
        if (usualWorst is { } sector) voice.Append($" Você costuma perder mais tempo no {OrdinalSector(sector)} setor.");

        var markdown = new StringBuilder();
        markdown.AppendLine($"# Relatório de sessão — {track}");
        markdown.AppendLine();
        markdown.AppendLine($"- Carro: {(string.IsNullOrWhiteSpace(car) ? "não identificado" : car)}");
        markdown.AppendLine($"- Sessão: {RaceFormat.SessionKindText(kind)}");
        markdown.AppendLine($"- Voltas: {withTime.Count} (válidas: {valid.Count})");
        if (best is not null) markdown.AppendLine($"- Melhor volta: {RaceFormat.LapTime(best.LapTimeSec)} (volta {best.LapNumber})");
        if (ideal.HasData)
        {
            var sectors = string.Join(" · ", ideal.BestSectorsSec.Select((s, i) => $"S{i + 1} {RaceFormat.LapTime(s)}"));
            markdown.AppendLine($"- Volta ideal: {RaceFormat.LapTime(ideal.IdealTimeSec)} ({sectors})");
        }

        if (averageFuel is { } avgFuel) markdown.AppendLine($"- Consumo médio: {RaceFormat.Liters(avgFuel, "0.00")} por volta");
        if (usualWorst is { } worst) markdown.AppendLine($"- Setor onde mais perde tempo: {OrdinalSector(worst)}");
        markdown.AppendLine();
        markdown.AppendLine("| Volta | Tempo | Válida | Combustível | Setores |");
        markdown.AppendLine("|---|---|---|---|---|");
        foreach (var lap in withTime)
        {
            var sectors = lap.SectorTimesSec.Length > 0
                ? string.Join(" · ", lap.SectorTimesSec.Select(s => s > 0 ? s.ToString("0.000", PtBr) : "—"))
                : "—";
            markdown.AppendLine($"| {lap.LapNumber} | {RaceFormat.LapTime(lap.LapTimeSec)} | {(lap.Valid ? "sim" : "não")} | {(lap.FuelUsedLiters is { } fuel ? RaceFormat.Liters(fuel, "0.00") : "—")} | {sectors} |");
        }

        return new SessionReport
        {
            Laps = withTime.Count,
            ValidLaps = valid.Count,
            BestLapSec = best?.LapTimeSec,
            IdealLapSec = ideal.HasData ? ideal.IdealTimeSec : null,
            AverageFuelPerLap = averageFuel,
            UsualWorstSector = usualWorst,
            VoiceSummary = voice.ToString(),
            Markdown = markdown.ToString(),
        };
    }

    public static string OrdinalSector(int sector) => sector switch
    {
        1 => "primeiro",
        2 => "segundo",
        3 => "terceiro",
        4 => "quarto",
        _ => $"{sector}º",
    };
}
