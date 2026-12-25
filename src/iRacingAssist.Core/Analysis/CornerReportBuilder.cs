using System.Text;
using iRacingAssist.Core.Formatting;

namespace iRacingAssist.Core.Analysis;

/// <summary>Monta o relatório pós-corrida por curva (markdown) e o nome da sessão.</summary>
public static class CornerReportBuilder
{
    public static string SessionName(string track, string car, Telemetry.SessionKind kind, DateTimeOffset startedAt)
    {
        var t = string.IsNullOrWhiteSpace(track) ? "pista não identificada" : track.Trim();
        var c = string.IsNullOrWhiteSpace(car) ? "carro não identificado" : car.Trim();
        return $"{RaceFormat.SessionKindText(kind)} — {t} — {c} — {startedAt.ToLocalTime():dd/MM HH:mm}";
    }

    public static string BuildMarkdown(string track, string car, Telemetry.SessionKind kind, DateTimeOffset startedAt,
        IReadOnlyList<LapRecord> laps, LapRecord? baseLap = null, LapRecord? compareLap = null)
    {
        var ptBr = RaceFormat.PtBr;
        var withTime = laps.Where(l => l.LapTimeSec > 0).ToList();
        var md = new StringBuilder();
        md.AppendLine($"# Relatório pós-corrida — {track}");
        md.AppendLine();
        md.AppendLine($"- Evento: {RaceFormat.SessionKindText(kind)}");
        md.AppendLine($"- Carro: {(string.IsNullOrWhiteSpace(car) ? "não identificado" : car)}");
        md.AppendLine($"- Data: {startedAt.ToLocalTime():dd/MM/yyyy HH:mm}");
        if (withTime.Count == 0)
        {
            md.AppendLine();
            md.AppendLine("Nenhuma volta completa gravada nesta sessão.");
            return md.ToString();
        }

        var valid = withTime.Where(l => l.Valid).ToList();
        var best = baseLap ?? DrivingPerformanceAnalyzer.BestValid(withTime) ?? withTime.OrderBy(l => l.LapTimeSec).First();
        var ideal = DrivingPerformanceAnalyzer.IdealLap(withTime);
        md.AppendLine($"- Voltas: {withTime.Count} (válidas: {valid.Count})");
        md.AppendLine($"- Melhor volta: {RaceFormat.LapTime(best.LapTimeSec)} (volta {best.LapNumber})");
        if (ideal.HasData)
        {
            md.AppendLine($"- Volta ideal (melhores setores): {RaceFormat.LapTime(ideal.IdealTimeSec)} — " +
                          string.Join(" · ", ideal.BestSectorsSec.Select((s, i) => $"S{i + 1} {RaceFormat.LapTime(s)}")));
        }

        var withCorners = valid.Where(l => l.Corners.Length > 0).ToList();
        if (withCorners.Count == 0)
        {
            md.AppendLine();
            md.AppendLine("Esta sessão foi gravada sem o traço detalhado (análise por curva indisponível).");
            return md.ToString();
        }

        var bestPerCorner = CornerAnalyzer.BestPerCorner(withCorners);
        if (bestPerCorner.Count > 0)
        {
            md.AppendLine();
            md.AppendLine("## Melhores tempos por trecho");
            md.AppendLine();
            md.AppendLine("| Trecho | Freada (onde) | Melhor tempo | Volta | Ápice | Saída |");
            md.AppendLine("|---|---|---|---|---|---|");
            foreach (var b in bestPerCorner)
            {
                var c = best.Corners.FirstOrDefault(x => x.Index == b.CornerIndex);
                var where = c is null ? "—" : $"{c.BrakeStartPct * 100:0.0}% ({c.BrakeStartMeters:0} m)";
                md.AppendLine($"| C{b.CornerIndex} | {where} | {b.BestTimeSec.ToString("0.00", ptBr)} s | {b.LapNumber} | {b.ApexSpeedKmh.ToString("0", ptBr)} km/h | {b.ExitSpeedKmh.ToString("0", ptBr)} km/h |");
            }
        }

        var compare = compareLap ?? valid.OrderBy(l => l.LapTimeSec).LastOrDefault();
        if (compare is not null && compare.Corners.Length > 0 && !ReferenceEquals(compare, best))
        {
            var deltas = CornerAnalyzer.Compare(best, compare);
            md.AppendLine();
            md.AppendLine($"## Volta {compare.LapNumber} ({RaceFormat.LapTime(compare.LapTimeSec)}) comparada com a volta {best.LapNumber} ({RaceFormat.LapTime(best.LapTimeSec)})");
            md.AppendLine();
            md.AppendLine("| Curva | Freada (início / tempo) | Entrada | Ápice | Saída | Trecho | Δ tempo | Observação |");
            md.AppendLine("|---|---|---|---|---|---|---|---|");
            foreach (var d in deltas)
            {
                var lap = d.Lap ?? d.Reference;
                var brake = d.Matched ? $"{lap.BrakeStartMeters.ToString("0", ptBr)} m / {lap.BrakeTimeSec.ToString("0.00", ptBr)} s" : "—";
                var delta = d.Matched ? $"{(d.DeltaTimeSec >= 0 ? "+" : "")}{d.DeltaTimeSec.ToString("0.00", ptBr)} s" : "—";
                md.AppendLine($"| C{d.CornerIndex} | {brake} | {(d.Matched ? lap.EntrySpeedKmh.ToString("0", ptBr) : "—")} km/h | {(d.Matched ? lap.ApexSpeedKmh.ToString("0", ptBr) : "—")} km/h | {(d.Matched ? lap.ExitSpeedKmh.ToString("0", ptBr) : "—")} km/h | {(d.Matched ? lap.TimeSec.ToString("0.00", ptBr) + " s" : "—")} | {delta} | {d.Note} |");
            }

            var losses = deltas.Where(d => d.Matched && d.DeltaTimeSec > 0.005).OrderByDescending(d => d.DeltaTimeSec).ToList();
            if (losses.Count > 0)
            {
                md.AppendLine();
                md.AppendLine("## Onde melhorar (por tempo perdido)");
                md.AppendLine();
                var rank = 1;
                foreach (var loss in losses.Take(5))
                {
                    md.AppendLine($"{rank++}. **C{loss.CornerIndex}** (curva em {loss.ApexPct * 100:0.0}% da volta): **+{loss.DeltaTimeSec.ToString("0.00", ptBr)} s** — {loss.Note}.");
                }
            }
        }

        md.AppendLine();
        md.AppendLine("---");
        md.AppendLine($"Gerado pelo Curva Um Voice em {DateTimeOffset.Now:dd/MM/yyyy HH:mm}. Dados só de leitura da telemetria oficial; nada foi alterado no jogo.");
        return md.ToString();
    }
}
