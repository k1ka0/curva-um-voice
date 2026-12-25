using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Strategy;

public enum FuelVerdict
{
    Unknown,
    Enough,
    Marginal,
    NotEnough,
}

/// <summary>Calculos de combustivel para a pergunta "da para terminar?".</summary>
public sealed record FuelPlan
{
    public double? FuelLiters { get; init; }
    public int Samples { get; init; }
    public double? MedianPerLap { get; init; }
    public double? AveragePerLap { get; init; }
    public double? MaxPerLap { get; init; }
    public double? LastLapPerLap { get; init; }
    public double? AutonomyLaps { get; init; }
    public int? LapsRemaining { get; init; }
    public double? MarginLaps { get; init; }
    public double? FuelNeededLiters { get; init; }
    public double? FuelShortfallLiters { get; init; }
    public double? EstimatedLapSec { get; init; }
    public FuelVerdict Verdict { get; init; } = FuelVerdict.Unknown;
}

public static class FuelPlanCalculator
{
    public static FuelPlan Compute(TelemetrySnapshot s, FuelTracker tracker, double marginLaps)
    {
        var fuel = s.FuelLiters;
        var median = tracker.MedianLitersPerLap;
        var estimateLap = EstimateLapSeconds(s);

        double? autonomy = null;
        if (fuel is not null && median is > 0)
        {
            autonomy = Math.Floor(fuel.Value / median.Value);
        }

        var lapsRemaining = RemainingLaps(s, estimateLap);

        double? needed = null;
        double? shortfall = null;
        var verdict = FuelVerdict.Unknown;

        if (fuel is not null && median is > 0 && lapsRemaining is > 0)
        {
            var withMargin = (lapsRemaining.Value + Math.Max(0, marginLaps)) * median.Value;
            needed = withMargin;
            var withoutMargin = lapsRemaining.Value * median.Value;
            if (fuel.Value >= withMargin)
            {
                verdict = FuelVerdict.Enough;
            }
            else if (fuel.Value >= withoutMargin)
            {
                verdict = FuelVerdict.Marginal;
            }
            else
            {
                verdict = FuelVerdict.NotEnough;
                shortfall = withMargin - fuel.Value;
            }
        }

        return new FuelPlan
        {
            FuelLiters = fuel,
            Samples = tracker.Samples.Count,
            MedianPerLap = median,
            AveragePerLap = tracker.AverageLitersPerLap,
            MaxPerLap = tracker.MaxLitersPerLap,
            LastLapPerLap = tracker.LastLapLiters,
            AutonomyLaps = autonomy,
            LapsRemaining = lapsRemaining,
            MarginLaps = marginLaps,
            FuelNeededLiters = needed,
            FuelShortfallLiters = shortfall,
            EstimatedLapSec = estimateLap,
            Verdict = verdict,
        };
    }

    /// <summary>Tempo de volta usado para converter tempo restante em voltas.</summary>
    public static double? EstimateLapSeconds(TelemetrySnapshot s)
    {
        if (s.LapBestSec is > 0) return s.LapBestSec;
        if (s.LapLastSec is > 0) return s.LapLastSec;
        return null;
    }

    public static int? RemainingLaps(TelemetrySnapshot s, double? lapSec)
    {
        if (s.SessionKind == SessionKind.Race)
        {
            if (s.SessionLapsRemain is > 0) return s.SessionLapsRemain;
            if (s.SessionLapsTotal is > 0 && s.Lap is > 0)
            {
                return Math.Max(0, s.SessionLapsTotal.Value - s.Lap.Value + 1);
            }
            if (s.SessionTimeRemainSec is > 0 && lapSec is > 0)
            {
                return (int)Math.Ceiling(s.SessionTimeRemainSec.Value / lapSec.Value);
            }
        }

        return null;
    }
}
