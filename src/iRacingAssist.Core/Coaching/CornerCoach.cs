using System.Globalization;
using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Formatting;

namespace iRacingAssist.Core.Coaching;

/// <summary>Dica de uma curva: comparacao com a melhor volta do piloto (freia antes, apice, saida, delta).</summary>
public sealed record CornerTip(int CornerIndex, bool HasTip, string Kind, double DeltaTimeSec, string Text, string Short);

/// <summary>
/// Coach deterministico por curva. Referencia = melhor volta valida com curvas da sessao; alvo =
/// ultima volta valida com curvas (ou a que o piloto escolher). A frase traz os numeros do
/// CornerAnalyzer: distancia de freada, apice, saida e o tempo perdido no trecho.
/// </summary>
public static class CornerCoach
{
    private static readonly CultureInfo PtBr = RaceFormat.PtBr;

    public static LapRecord? ReferenceLap(IReadOnlyList<LapRecord> laps) =>
        laps.Where(l => l.Valid && l.LapTimeSec > 0 && l.Corners.Length > 0).OrderBy(l => l.LapTimeSec).FirstOrDefault()
        ?? laps.Where(l => l.LapTimeSec > 0 && l.Corners.Length > 0).OrderBy(l => l.LapTimeSec).FirstOrDefault();

    public static LapRecord? LastLapWithCorners(IReadOnlyList<LapRecord> laps, LapRecord? exclude = null) =>
        laps.Where(l => l.Valid && l.LapTimeSec > 0 && l.Corners.Length > 0 && !ReferenceEquals(l, exclude)).OrderByDescending(l => l.LapNumber).FirstOrDefault()
        ?? laps.Where(l => l.LapTimeSec > 0 && l.Corners.Length > 0 && !ReferenceEquals(l, exclude)).OrderByDescending(l => l.LapNumber).FirstOrDefault();

    /// <summary>Dica para uma curva (numero da curva na pista).</summary>
    public static CornerTip TipFor(IReadOnlyList<LapRecord> laps, int corner, LapRecord? against = null)
    {
        var reference = ReferenceLap(laps);
        if (reference is null)
        {
            return new CornerTip(corner, false, "none", 0,
                "Ainda não tenho voltas válidas com curvas nesta sessão para analisar essa curva.", "");
        }

        var target = against ?? LastLapWithCorners(laps, reference) ?? reference;
        if (ReferenceEquals(target, reference))
        {
            return new CornerTip(corner, false, "none", 0,
                $"Nesta sessão eu ainda tenho só a sua melhor volta ({RaceFormat.LapTime(reference.LapTimeSec)}). Preciso de mais uma volta com curvas para analisar a curva {corner}.", "");
        }

        var deltas = CornerAnalyzer.Compare(reference, target);
        var delta = deltas.FirstOrDefault(d => d.CornerIndex == corner);
        if (delta is null)
        {
            var count = reference.Corners.Length;
            return new CornerTip(corner, false, "none", 0,
                $"Não encontrei a curva {corner} nesta pista — nas voltas gravadas eu detectei {count} curva{(count == 1 ? "" : "s")} com freada.", "");
        }

        if (!delta.Matched || delta.Lap is null)
        {
            return new CornerTip(corner, false, "none", 0, $"A curva {corner} não foi registrada na sua última volta — não tenho como comparar.", "");
        }

        var lap = delta.Lap;
        var lost = delta.DeltaTimeSec;
        var lostText = lost >= 0
            ? $"perde {lost.ToString("0.00", PtBr)} s"
            : $"ganha {Math.Abs(lost).ToString("0.00", PtBr)} s";
        var intro = $"Na curva {corner} você {lostText} em relação à sua melhor volta ({RaceFormat.LapTime(reference.LapTimeSec)}): {delta.Note}.";

        // sem problema relevante
        var brakeBad = delta.DeltaBrakeStartMeters <= -8;
        var apexBad = delta.DeltaApexKmh <= -3;
        var exitBad = delta.DeltaExitKmh <= -3;
        var pickupBad = delta.DeltaThrottlePickupM >= 4;
        if (lost <= 0.03 && !brakeBad && !apexBad && !exitBad && !pickupBad)
        {
            return new CornerTip(corner, true, "ok", lost,
                $"Curva {corner}: está bem — {lap.TimeSec.ToString("0.00", PtBr)} s no trecho, praticamente igual à sua melhor volta ({RaceFormat.LapTime(reference.LapTimeSec)}).",
                $"C{corner}: ok");
        }

        // dica principal: o maior problema
        var kind = brakeBad ? "brake" : exitBad || pickupBad ? "exit" : apexBad ? "apex" : "time";
        string advice;
        switch (kind)
        {
            case "brake":
                var later = Math.Max(5, (int)Math.Round(Math.Abs(delta.DeltaBrakeStartMeters) / 2.0 / 5.0) * 5);
                advice = $"Tente frear cerca de {later} metros mais tarde.";
                break;
            case "exit":
                advice = "Tente acelerar mais cedo na saída, progressivo, para sair com mais velocidade.";
                break;
            case "apex":
                advice = "Procure abrir o ápice um pouco mais cedo, sem tirar velocidade no meio da curva.";
                break;
            default:
                advice = "Compare o traçado desse trecho na janela Relatórios.";
                break;
        }

        var text = intro + " " + advice;
        var sign = lost >= 0 ? "+" : "−";
        var shortText = $"C{corner}: {sign}{Math.Abs(lost).ToString("0.00", PtBr)} s · {delta.Note}";
        return new CornerTip(corner, true, kind, lost, text, shortText);
    }

    /// <summary>A curva onde mais se perde tempo (maior delta positivo na ultima volta vs melhor), ignorando curvas silenciadas.</summary>
    public static CornerTip? BiggestGain(IReadOnlyList<LapRecord> laps, IReadOnlySet<int>? muted = null)
    {
        var reference = ReferenceLap(laps);
        var target = LastLapWithCorners(laps, reference);
        if (reference is null || target is null) return null;

        CornerDelta? worst = null;
        foreach (var d in CornerAnalyzer.Compare(reference, target))
        {
            if (!d.Matched) continue;
            if (muted is not null && muted.Contains(d.CornerIndex)) continue;
            if (d.DeltaTimeSec <= 0.03) continue;
            if (worst is null || d.DeltaTimeSec > worst.DeltaTimeSec) worst = d;
        }

        return worst is null ? null : TipFor(laps, worst.CornerIndex, target);
    }
}
