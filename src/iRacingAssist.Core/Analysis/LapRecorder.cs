using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Analysis;

/// <summary>
/// Monta o perfil de cada volta a partir do fluxo de telemetria: 101 pontos por LapDistPct
/// (velocidade, acelerador, freio, marcha, tempo na volta) e os tempos dos setores oficiais.
/// Volta so conta como valida se foi gravada desde o inicio e nao passou pela rua de box.
/// </summary>
public sealed class LapRecorder
{
    public const int ProfilePoints = 101;
    public const int MaxTracePoints = 500;

    private readonly double[] _sectorStarts;
    private readonly List<LapRecord> _laps = new();
    private readonly List<TraceSample> _trace = new();
    private readonly LapPoint?[] _points = new LapPoint?[ProfilePoints];
    private double[] _sectorEndTimes = Array.Empty<double>();
    private bool[] _sectorHit = Array.Empty<bool>();

    private int _currentLap = -1;
    private bool _started;
    private bool _coveredFromStart;
    private bool _pitRoad;
    private int _lastFilled = -1;
    private double? _fuelAtLapStart;
    private double? _fuelPrev;
    private double _lastLapTimeShown;

    public LapRecorder(double[]? sectorStarts = null)
    {
        var starts = (sectorStarts is { Length: >= 2 } ? sectorStarts : LapRecord.DefaultSectors)
            .OrderBy(x => x).ToArray();
        _sectorStarts = starts.Length > 0 && Math.Abs(starts[0]) < 0.0001 ? starts : starts.Prepend(0.0).ToArray();
        ResetSectorState();
    }

    public int MaxLapsKept { get; set; } = 200;

    /// <summary>Copia das voltas: seguro para ler na UI enquanto o poller grava.</summary>
    public IReadOnlyList<LapRecord> Laps => _laps.ToArray();

    public event Action<LapRecord>? LapCompleted;

    public void Reset()
    {
        _laps.Clear();
        ResetLap();
        _currentLap = -1;
        _started = false;
        _fuelPrev = null;
    }

    /// <summary>Consome um snapshot; devolve a volta recem-fechada (se o piloto completou uma).</summary>
    public LapRecord? Observe(TelemetrySnapshot snapshot)
    {
        if (snapshot.Mode == SourceMode.Disconnected) return null;
        if (snapshot.Lap is not { } lap || snapshot.LapDistPct is not { } pct) return null;
        pct = Math.Clamp(pct, 0, 1);

        LapRecord? completed = null;
        if (!_started || lap != _currentLap)
        {
            if (_started && lap == _currentLap + 1)
            {
                completed = Complete(snapshot);
            }

            StartLap(lap, pct, snapshot);
        }

        // apos cruzar a linha, a SDK devolve o tempo da volta anterior por alguns quadros:
        // quando o tempo zera de verdade, recomeca a marcacao dos pontos deste inicio de volta
        if (snapshot.LapCurrentSec is { } current && _lastLapTimeShown > 5 && current < 2 && current < _lastLapTimeShown - 2)
        {
            StartLap(lap, pct, snapshot);
        }

        if (snapshot.LapCurrentSec is { } shown) _lastLapTimeShown = shown;

        if (snapshot.OnPitRoad || snapshot.InGarage) _pitRoad = true;

        var index = Math.Clamp((int)Math.Round(pct * 100), 0, ProfilePoints - 1);
        var time = snapshot.LapCurrentSec ?? 0;
        var point = new LapPoint(index, snapshot.SpeedKmh ?? 0, snapshot.Throttle ?? 0, snapshot.Brake ?? 0,
            (int)Math.Round(snapshot.Gear ?? 0), time);
        while (_lastFilled < index)
        {
            _lastFilled++;
            _points[_lastFilled] = point;
        }

        for (var i = 1; i < _sectorStarts.Length && i - 1 < _sectorHit.Length; i++)
        {
            if (_sectorHit[i - 1] || pct < _sectorStarts[i]) continue;
            _sectorHit[i - 1] = true;
            _sectorEndTimes[i - 1] = time;
        }

        if (_started && snapshot.OnTrack && !snapshot.OnPitRoad && !snapshot.InGarage)
        {
            _trace.Add(new TraceSample(
                time,
                pct,
                snapshot.SpeedKmh ?? 0,
                snapshot.Brake ?? 0,
                snapshot.Throttle ?? 0,
                snapshot.SteeringRad ?? 0,
                (int)Math.Round(snapshot.Gear ?? 0),
                snapshot.LatAccel ?? 0,
                snapshot.LongAccel ?? 0,
                snapshot.Lat ?? 0,
                snapshot.Lon ?? 0));
        }

        _fuelPrev = snapshot.FuelLiters;
        return completed;
    }

    private void StartLap(int lap, double pct, TelemetrySnapshot snapshot)
    {
        _currentLap = lap;
        _started = true;
        _coveredFromStart = pct < 0.05;
        _pitRoad = false;
        _lastFilled = -1;
        Array.Clear(_points);
        _trace.Clear();
        ResetSectorState();
        _fuelAtLapStart = snapshot.FuelLiters;
        _fuelPrev = snapshot.FuelLiters;
        _lastLapTimeShown = snapshot.LapCurrentSec ?? 0;
    }

    private void ResetSectorState()
    {
        // limites internos: para [0, 0.333, 0.666] sao 2 limites e 3 setores
        var count = Math.Max(0, _sectorStarts.Length - 1);
        _sectorEndTimes = new double[count];
        _sectorHit = new bool[count];
        Array.Clear(_sectorHit);
        Array.Clear(_sectorEndTimes);
    }

    private LapRecord? Complete(TelemetrySnapshot snapshot)
    {
        var lapTime = snapshot.LapLastSec ?? 0;
        if (lapTime <= 0) return null;

        var points = new LapPoint[ProfilePoints];
        var last = new LapPoint(0, 0, 0, 0, 0, 0);
        for (var i = 0; i < ProfilePoints; i++)
        {
            points[i] = _points[i] ?? (i == 0 ? last : last);
            if (_points[i] is { } p) last = p;
        }

        var sectorTimes = BuildSectorTimes(lapTime);
        var fuelUsed = _fuelAtLapStart is { } start && snapshot.FuelLiters is { } end ? Math.Max(0, start - end) : (double?)null;
        var trackLengthKm = snapshot.TrackLengthKm ?? 0;
        // as curvas sao medidas sobre o traco bruto (60 Hz); o traco guardado e reduzido para os graficos
        var corners = CornerAnalyzer.Analyze(_trace, trackLengthKm, lapTime);
        var trace = Downsample(_trace);

        var record = new LapRecord
        {
            LapNumber = _currentLap,
            LapTimeSec = lapTime,
            // com amostragem mais grossa (demo acelerada) o ultimo ponto pode ser 99: a troca de volta ja fecha a volta
            Valid = _coveredFromStart && !_pitRoad && _lastFilled >= ProfilePoints - 3,
            FuelUsedLiters = fuelUsed,
            TrackLengthKm = trackLengthKm,
            Points = points,
            SectorTimesSec = sectorTimes,
            SectorStarts = _sectorStarts.ToArray(),
            RecordedAt = DateTimeOffset.Now,
            Trace = trace,
            Corners = corners.ToArray(),
        };

        _laps.Add(record);
        while (_laps.Count > MaxLapsKept) _laps.RemoveAt(0);
        LapCompleted?.Invoke(record);
        return record;
    }

    private double[] BuildSectorTimes(double lapTime)
    {
        var hits = _sectorHit.Length;
        var times = new double[hits + 1];
        var previous = 0.0;
        for (var i = 0; i < hits; i++)
        {
            var end = _sectorEndTimes[i];
            times[i] = end > previous ? end - previous : 0;
            if (end > previous) previous = end;
        }

        var tail = lapTime - previous;
        times[hits] = tail > 0 ? tail : 0;
        return times;
    }

    private void ResetLap()
    {
        _coveredFromStart = false;
        _pitRoad = false;
        _lastFilled = -1;
        Array.Clear(_points);
        _trace.Clear();
        ResetSectorState();
    }

    /// <summary>Reduz o traço bruto para ate MaxTracePoints (mantendo o primeiro e o ultimo) para graficos e banco.</summary>
    private static TraceSample[] Downsample(List<TraceSample> samples)
    {
        if (samples.Count == 0) return Array.Empty<TraceSample>();
        if (samples.Count <= MaxTracePoints) return samples.ToArray();
        var step = (int)Math.Ceiling(samples.Count / (double)MaxTracePoints);
        var list = new List<TraceSample>(MaxTracePoints + 1);
        for (var i = 0; i < samples.Count; i += step) list.Add(samples[i]);
        if (!ReferenceEquals(list[^1], samples[^1]) && list[^1] != samples[^1]) list.Add(samples[^1]);
        return list.ToArray();
    }
}
