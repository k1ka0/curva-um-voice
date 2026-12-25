using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Strategy;

public enum FuelVerdict
{
    Unknown,
    Enough,
    Marginal,
    NotEnough,
}

/// <summary>De onde veio o consumo por volta usado no calculo.</summary>
public enum FuelBasis
{
    None,
    Measured,
    InstantRate,
    Memory,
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

    /// <summary>Consumo efetivamente usado: medido > instantaneo (FuelUsePerHour) > memoria carro@pista.</summary>
    public double? EffectivePerLap { get; init; }
    public FuelBasis Basis { get; init; } = FuelBasis.None;
    public int MemorySamples { get; init; }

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
    public static FuelPlan Compute(
        TelemetrySnapshot s,
        FuelTracker tracker,
        double marginLaps,
        double? memoryPerLap = null,
        int memorySamples = 0)
    {
        var fuel = s.FuelLiters;
        var measured = tracker.MedianLitersPerLap;
        var estimateLap = EstimateLapSeconds(s);
        var instant = InstantRatePerLap(s, estimateLap);

        double? effective = null;
        var basis = FuelBasis.None;
        if (measured is > 0)
        {
            effective = measured;
            basis = FuelBasis.Measured;
        }
        else if (instant is > 0)
        {
            effective = instant;
            basis = FuelBasis.InstantRate;
        }
        else if (memoryPerLap is > 0)
        {
            effective = memoryPerLap;
            basis = FuelBasis.Memory;
        }

        double? autonomy = null;
        if (fuel is not null && effective is > 0)
        {
            autonomy = Math.Floor(fuel.Value / effective.Value);
        }

        var lapsRemaining = RemainingLaps(s, estimateLap);

        double? needed = null;
        double? shortfall = null;
        var verdict = FuelVerdict.Unknown;

        if (fuel is not null && effective is > 0 && lapsRemaining is > 0)
        {
            var withMargin = (lapsRemaining.Value + Math.Max(0, marginLaps)) * effective.Value;
            needed = withMargin;
            var withoutMargin = lapsRemaining.Value * effective.Value;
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
            MedianPerLap = measured,
            AveragePerLap = tracker.AverageLitersPerLap,
            MaxPerLap = tracker.MaxLitersPerLap,
            LastLapPerLap = tracker.LastLapLiters,
            EffectivePerLap = effective,
            Basis = basis,
            MemorySamples = memorySamples,
            AutonomyLaps = autonomy,
            LapsRemaining = lapsRemaining,
            MarginLaps = marginLaps,
            FuelNeededLiters = needed,
            FuelShortfallLiters = shortfall,
            EstimatedLapSec = estimateLap,
            Verdict = verdict,
        };
    }

    /// <summary>Consumo por volta estimado pelo consumo instantaneo (L/h) da SDK, valido ja na 1a volta.</summary>
    public static double? InstantRatePerLap(TelemetrySnapshot s, double? lapSec)
    {
        if (s.FuelUsePerHour is not > 0.5) return null;
        if (lapSec is not > 5) return null;
        return s.FuelUsePerHour.Value / 3600.0 * lapSec.Value;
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
            // SessionLapsRemainEx: na iRacing devolve 32767 quando a sessao nao tem limite de voltas.
            if (s.SessionLapsRemainEx is >= 0 and < 30000) return s.SessionLapsRemainEx;
            if (s.SessionLapsRemain is > 0) return s.SessionLapsRemain;
            if (s.SessionLapsTotal is > 0 && s.Lap is > 0)
            {
                return Math.Max(0, s.SessionLapsTotal.Value - s.Lap.Value + 1);
            }
            if (s.SessionTimeRemainSec is > 0 and < 604800 && lapSec is > 0)
            {
                return (int)Math.Ceiling(s.SessionTimeRemainSec.Value / lapSec.Value);
            }
        }

        return null;
    }
}
