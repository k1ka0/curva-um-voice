using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Engineer;

/// <summary>Retrato do que o engenheiro sabe no instante atual.</summary>
public sealed record RaceEngineerState
{
    public TelemetrySnapshot Telemetry { get; init; } = new();
    public FuelPlan Fuel { get; init; } = new();
}

public sealed class RaceEngineerService
{
    private readonly FuelTracker _fuelTracker;
    private readonly double _marginLaps;

    public RaceEngineerService(FuelTracker? fuelTracker = null, double marginLaps = 0.5)
    {
        _fuelTracker = fuelTracker ?? new FuelTracker();
        _marginLaps = Math.Max(0, marginLaps);
        State = new RaceEngineerState();
    }

    public RaceEngineerState State { get; private set; }

    public RaceEngineerState Process(TelemetrySnapshot snapshot)
    {
        _fuelTracker.Observe(snapshot);
        State = new RaceEngineerState
        {
            Telemetry = snapshot,
            Fuel = FuelPlanCalculator.Compute(snapshot, _fuelTracker, _marginLaps),
        };
        return State;
    }

    public void Reset()
    {
        _fuelTracker.Reset();
        State = new RaceEngineerState();
    }
}
