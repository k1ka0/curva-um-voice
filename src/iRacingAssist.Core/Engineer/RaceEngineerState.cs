using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Race;
using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Engineer;

/// <summary>Retrato do que o engenheiro sabe no instante atual.</summary>
public sealed record RaceEngineerState
{
    public TelemetrySnapshot Telemetry { get; init; } = new();
    public FuelPlan Fuel { get; init; } = new();

    /// <summary>Voltas gravadas nesta sessao (perfil de 101 pontos + setores).</summary>
    public IReadOnlyList<LapRecord> Laps { get; init; } = Array.Empty<LapRecord>();

    /// <summary>Resumo do historico guardado para este carro nesta pista.</summary>
    public LapHistorySummary History { get; init; } = new();

    /// <summary>Plano de corrida (stints/paradas) calculado a partir do combustivel e do tempo restante.</summary>
    public RacePlan Plan { get; init; } = new();

    /// <summary>Outros carros: frente, tras, lider, lider da classe (relativos).</summary>
    public RaceField Field { get; init; } = new();
}

public sealed class RaceEngineerService
{
    private readonly FuelTracker _fuelTracker;
    private double _marginLaps;
    private readonly FuelMemoryStore? _memory;
    private string _sessionKey = "";
    private DateTime _lastMemorySave = DateTime.MinValue;

    public RaceEngineerService(FuelTracker? fuelTracker = null, double marginLaps = 0.5, FuelMemoryStore? memory = null)
    {
        _fuelTracker = fuelTracker ?? new FuelTracker();
        _marginLaps = Math.Max(0, marginLaps);
        _memory = memory;
        State = new RaceEngineerState();
    }

    public RaceEngineerState State { get; private set; }

    /// <summary>Custo estimado de uma parada (segundos) — usado no plano e mostrado no texto.</summary>
    public double PitLossSeconds { get; set; } = 30;

    /// <summary>Margem de seguranca em voltas (pode ser alterada em runtime pela tela de Configuracao).</summary>
    public double MarginLaps
    {
        get => _marginLaps;
        set => _marginLaps = Math.Max(0, value);
    }

    public RaceEngineerState Process(TelemetrySnapshot snapshot, IReadOnlyList<LapRecord>? laps = null, LapHistorySummary? history = null)
    {
        var key = FuelMemoryStore.KeyFor(snapshot.CarName, snapshot.TrackName);
        if (key != _sessionKey)
        {
            // trocou de carro/pista/sessao: consumo medido recomeca, memoria do combo continua valendo
            _fuelTracker.Reset();
            _sessionKey = key;
        }

        var sample = _fuelTracker.Observe(snapshot);
        if (sample is { } used && key.Length > 0 && _memory is not null)
        {
            _memory.AddSample(key, used);
            if ((DateTime.UtcNow - _lastMemorySave).TotalSeconds > 20)
            {
                _memory.Save();
                _lastMemorySave = DateTime.UtcNow;
            }
        }

        var memoryAvg = _memory?.AveragePerLap(key);
        var memoryCount = _memory?.Count(key) ?? 0;

        var fuel = FuelPlanCalculator.Compute(snapshot, _fuelTracker, _marginLaps, memoryAvg, memoryCount);
        State = new RaceEngineerState
        {
            Telemetry = snapshot,
            Fuel = fuel,
            Laps = laps ?? Array.Empty<LapRecord>(),
            History = history ?? new LapHistorySummary(),
            Plan = RacePlanCalculator.Compute(fuel, snapshot, PitLossSeconds),
            Field = RaceFieldBuilder.Build(snapshot),
        };
        return State;
    }

    public void Reset()
    {
        _fuelTracker.Reset();
        State = new RaceEngineerState();
    }

    public void FlushMemory() => _memory?.Save();
}
