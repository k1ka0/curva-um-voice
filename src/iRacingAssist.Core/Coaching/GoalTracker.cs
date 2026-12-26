using System.Globalization;
using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Formatting;

namespace iRacingAssist.Core.Coaching;

public sealed record CornerGoal(int CornerIndex, double BestCornerSec, int BestLapNumber, double? LastCornerSec, double? GapSec);

public sealed record GoalStatus(
    bool HasGoal,
    double? GoalLapSec,
    double? BestLapSec,
    int? BestLapNumber,
    double? GapSec,
    string Text,
    IReadOnlyList<CornerGoal> Corners);

/// <summary>
/// Metas ao alcance do piloto: a meta e a volta ideal por setores quando existe (sempre abaixo ou
/// igual ao seu melhor tempo); sem setores, a meta e a propria melhor volta. Diz quanto falta e
/// quais curvas ainda dao para ganhar (melhor da sessao por curva vs sua ultima volta).
/// </summary>
public static class GoalTracker
{
    private static readonly CultureInfo PtBr = RaceFormat.PtBr;

    public static GoalStatus Build(IReadOnlyList<LapRecord> laps)
    {
        var valid = laps.Where(l => l.Valid && l.LapTimeSec > 0).OrderBy(l => l.LapTimeSec).ToList();
        if (valid.Count == 0)
        {
            return new GoalStatus(false, null, null, null, null, "Ainda não tenho voltas válidas para definir uma meta.", Array.Empty<CornerGoal>());
        }

        var best = valid[0];
        var ideal = DrivingPerformanceAnalyzer.IdealLap(valid);
        var hasIdeal = ideal.HasData && ideal.IdealTimeSec > 0 && ideal.IdealTimeSec <= best.LapTimeSec + 0.001;
        var goal = hasIdeal ? ideal.IdealTimeSec : best.LapTimeSec;
        var gap = Math.Max(0, best.LapTimeSec - goal);

        string text;
        if (!hasIdeal)
        {
            text = $"Sua meta é a sua melhor volta: {RaceFormat.LapTime(best.LapTimeSec)} (volta {best.LapNumber}). Ainda não tenho setores suficientes para calcular uma meta abaixo disso.";
        }
        else if (gap < 0.005)
        {
            text = $"Você já está na sua meta: a volta ideal por setores é {RaceFormat.LapTime(goal)} e a sua melhor volta é o mesmo tempo. Agora é repetir com consistência.";
        }
        else
        {
            text = $"Sua meta é a volta ideal por setores: {RaceFormat.LapTime(goal)}. Sua melhor volta é {RaceFormat.LapTime(best.LapTimeSec)} (volta {best.LapNumber}) — faltam {gap.ToString("0.00", PtBr)} s.";
        }

        // curvas onde ainda dá para ganhar (melhor por curva x última volta válida com curvas)
        var corners = new List<CornerGoal>();
        var perCorner = CornerAnalyzer.BestPerCorner(valid);
        var lastWithCorners = valid.Where(l => l.Corners.Length > 0).OrderByDescending(l => l.LapNumber).FirstOrDefault();
        if (perCorner.Count > 0 && lastWithCorners is not null)
        {
            foreach (var b in perCorner)
            {
                var last = lastWithCorners.Corners.FirstOrDefault(c => c.Index == b.CornerIndex);
                double? cornerGap = last is not null && last.TimeSec > 0 && b.BestTimeSec > 0 ? Math.Max(0, last.TimeSec - b.BestTimeSec) : null;
                corners.Add(new CornerGoal(b.CornerIndex, b.BestTimeSec, b.LapNumber, last?.TimeSec, cornerGap));
            }

            var toGain = corners.Where(c => (c.GapSec ?? 0) > 0.03).OrderByDescending(c => c.GapSec).Take(3).ToList();
            if (toGain.Count > 0)
            {
                var list = string.Join(", ", toGain.Select(c => $"curva {c.CornerIndex} ({c.GapSec!.Value.ToString("0.00", PtBr)} s)"));
                text += $" Onde ainda dá para ganhar: {list}.";
            }
        }

        return new GoalStatus(true, goal, best.LapTimeSec, best.LapNumber, gap, text, corners);
    }
}
