using System.Globalization;

namespace iRacingAssist.Core.Analysis;

/// <summary>Estado do pedal num ponto da volta (cor da linha no traçado).</summary>
public enum PedalState
{
    /// <summary>Sem pedal (coasting) — âmbar.</summary>
    Coasting,

    /// <summary>Acelerador cheio — verde.</summary>
    Accelerating,

    /// <summary>Acelerador parcial — âmbar.</summary>
    Partial,

    /// <summary>Freando — vermelho.</summary>
    Braking,
}

/// <summary>Um ponto (balde de distância) da comparação entre duas voltas.</summary>
public sealed record TraceBucket(
    double Pct,
    double TimeBaseSec,
    double TimeCompareSec,
    double DeltaSec,
    double SpeedBaseKmh,
    double SpeedCompareKmh,
    PedalState PedalBase,
    PedalState PedalCompare,
    double LatDeg,
    double LonDeg);

/// <summary>Comparação alinhada por distância entre a volta base e a volta comparada.</summary>
public sealed record TraceComparison
{
    public bool Available { get; init; }
    public string UnavailableReason { get; init; } = "";
    public IReadOnlyList<TraceBucket> Buckets { get; init; } = Array.Empty<TraceBucket>();

    /// <summary>Delta total (volta comparada − base) em segundos: positivo = comparada mais lenta.</summary>
    public double TotalDeltaSec { get; init; }

    /// <summary>Maior perda num trecho (delta positivo máximo de um balde para o outro).</summary>
    public double WorstDeltaSec { get; init; }
    public double WorstDeltaPct { get; init; }

    /// <summary>Maior ganho num trecho (delta negativo mais forte; 0 se nunca ganhou).</summary>
    public double BestDeltaSec { get; init; }
    public double BestDeltaPct { get; init; }

    /// <summary>Trecho mais lento em relação ao tempo: pct onde o delta mais subiu.</summary>
    public string Summary { get; init; } = "";
}

/// <summary>
/// Alinha duas voltas (TraceSample) por distância em N baldes (200 por padrão), interpola tempo e
/// velocidade, classifica o pedal de cada uma e calcula o delta acumulado (comparada − base).
/// </summary>
public static class LapTraceComparer
{
    public const int DefaultBuckets = 200;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static PedalState Classify(double throttle, double brake)
    {
        if (brake > 0.10) return PedalState.Braking;
        if (throttle >= 0.80) return PedalState.Accelerating;
        if (throttle >= 0.25) return PedalState.Partial;
        return PedalState.Coasting;
    }

    public static TraceComparison Compare(TraceSample[]? baseTrace, TraceSample[]? compareTrace, int buckets = DefaultBuckets)
    {
        if (buckets < 10) buckets = 10;
        if (baseTrace is not { Length: >= 20 } || compareTrace is not { Length: >= 20 })
        {
            return new TraceComparison { Available = false, UnavailableReason = "uma das voltas não tem traço detalhado suficiente" };
        }

        var b = Order(baseTrace);
        var c = Order(compareTrace);
        if (b.Length < 20 || c.Length < 20)
        {
            return new TraceComparison { Available = false, UnavailableReason = "traço sem cobertura de volta completa" };
        }

        var list = new List<TraceBucket>(buckets);
        for (var i = 0; i < buckets; i++)
        {
            var pct = buckets == 1 ? 0 : (double)i / (buckets - 1);
            var sb = At(b, pct);
            var sc = At(c, pct);
            list.Add(new TraceBucket(pct, sb.Time, sc.Time, sc.Time - sb.Time, sb.Speed, sc.Speed, sb.Pedal, sc.Pedal, sb.Lat, sb.Lon));
        }

        var total = list[^1].DeltaSec;
        var worst = 0.0;
        var worstPct = 0.0;
        var best = 0.0;
        var bestPct = 0.0;
        for (var i = 1; i < list.Count; i++)
        {
            var step = list[i].DeltaSec - list[i - 1].DeltaSec;
            if (step > worst)
            {
                worst = step;
                worstPct = (list[i].Pct + list[i - 1].Pct) / 2.0;
            }

            if (step < best)
            {
                best = step;
                bestPct = (list[i].Pct + list[i - 1].Pct) / 2.0;
            }
        }

        var summary = BuildSummary(total, worst, worstPct, best, bestPct);
        return new TraceComparison
        {
            Available = true,
            Buckets = list,
            TotalDeltaSec = total,
            WorstDeltaSec = worst,
            WorstDeltaPct = worstPct,
            BestDeltaSec = best,
            BestDeltaPct = bestPct,
            Summary = summary,
        };
    }

    private static string BuildSummary(double total, double worst, double worstPct, double best, double bestPct)
    {
        var sign = total >= 0 ? "+" : "−";
        var parts = new List<string>
        {
            $"Volta comparada {sign}{Math.Abs(total).ToString("0.00", PtBr)} s em relação à base",
        };
        if (worst > 0.005)
        {
            parts.Add($"maior perda no trecho de {Math.Round(worstPct * 100)}% da volta (+{worst.ToString("0.00", PtBr)} s)");
        }

        if (best < -0.005)
        {
            parts.Add($"maior ganho em {Math.Round(bestPct * 100)}% da volta ({best.ToString("0.00", PtBr)} s)");
        }

        return string.Join("; ", parts) + ".";
    }

    private static TraceSample[] Order(TraceSample[] trace) =>
        trace.Where(s => s.Pct is >= -0.001 and <= 1.001).OrderBy(s => s.Pct).ThenBy(s => s.TimeSec).ToArray();

    private static (double Time, double Speed, PedalState Pedal, double Lat, double Lon) At(TraceSample[] trace, double pct)
    {
        if (pct <= trace[0].Pct)
        {
            var s0 = trace[0];
            return (s0.TimeSec, s0.SpeedKmh, Classify(s0.Throttle, s0.Brake), s0.LatDeg, s0.LonDeg);
        }

        if (pct >= trace[^1].Pct)
        {
            var s1 = trace[^1];
            return (s1.TimeSec, s1.SpeedKmh, Classify(s1.Throttle, s1.Brake), s1.LatDeg, s1.LonDeg);
        }

        var lo = 0;
        var hi = trace.Length - 1;
        while (hi - lo > 1)
        {
            var mid = (lo + hi) / 2;
            if (trace[mid].Pct <= pct) lo = mid;
            else hi = mid;
        }

        var a = trace[lo];
        var b = trace[hi];
        var span = b.Pct - a.Pct;
        var f = span > 1e-9 ? (pct - a.Pct) / span : 0;
        f = Math.Clamp(f, 0, 1);
        var time = a.TimeSec + (b.TimeSec - a.TimeSec) * f;
        var speed = a.SpeedKmh + (b.SpeedKmh - a.SpeedKmh) * f;
        var throttle = a.Throttle + (b.Throttle - a.Throttle) * f;
        var brake = a.Brake + (b.Brake - a.Brake) * f;
        return (time, speed, Classify(throttle, brake), a.LatDeg, a.LonDeg);
    }
}
