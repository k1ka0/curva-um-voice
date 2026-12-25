using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Strategy;

/// <summary>
/// Deriva o consumo por volta do delta de combustivel entre cruzamentos de linha.
/// Voltas com reabastecimento sao descartadas.
/// </summary>
public sealed class FuelTracker
{
    public const double MinLapUseLiters = 0.05;

    private readonly int _window;
    private readonly List<double> _samples = new();
    private double? _fuelAtLapStart;
    private int? _lastLap;
    private bool _refueledThisLap;

    public FuelTracker(int window = 10)
    {
        _window = Math.Max(1, window);
    }

    public IReadOnlyList<double> Samples => _samples;

    /// <summary>Observa o snapshot; devolve o consumo recem-medido (L/volta) quando uma volta limpa fecha.</summary>
    public double? Observe(TelemetrySnapshot s) => Observe(s.FuelLiters, s.Lap, s.OnPitRoad);

    public double? Observe(double? fuelLiters, int? lap, bool onPitRoad)
    {
        if (fuelLiters is null || lap is null) return null;

        if (_lastLap is null)
        {
            _lastLap = lap;
            _fuelAtLapStart = fuelLiters;
            return null;
        }

        // Reabasteceu (nivel subiu): a volta corrente nao conta como consumo.
        if (_fuelAtLapStart is not null && fuelLiters.Value > _fuelAtLapStart.Value + 0.2)
        {
            _refueledThisLap = true;
            _fuelAtLapStart = fuelLiters;
        }

        if (onPitRoad) _refueledThisLap = true;

        if (lap.Value == _lastLap.Value)
        {
            return null;
        }

        double? sample = null;
        if (lap.Value > _lastLap.Value && _fuelAtLapStart is not null && !_refueledThisLap)
        {
            var used = _fuelAtLapStart.Value - fuelLiters.Value;
            if (used > MinLapUseLiters && used < 500)
            {
                _samples.Add(used);
                if (_samples.Count > _window) _samples.RemoveAt(0);
                sample = used;
            }
        }

        _lastLap = lap;
        _fuelAtLapStart = fuelLiters;
        _refueledThisLap = onPitRoad;
        return sample;
    }

    public double? LastLapLiters => _samples.Count == 0 ? null : _samples[^1];

    public double? AverageLitersPerLap => _samples.Count == 0 ? null : _samples.Average();

    public double? MedianLitersPerLap
    {
        get
        {
            if (_samples.Count == 0) return null;
            var sorted = _samples.OrderBy(x => x).ToArray();
            var mid = sorted.Length / 2;
            return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
        }
    }

    public double? MaxLitersPerLap => _samples.Count == 0 ? null : _samples.Max();

    public void Reset()
    {
        _samples.Clear();
        _fuelAtLapStart = null;
        _lastLap = null;
        _refueledThisLap = false;
    }
}
