namespace iRacingAssist.Core.Analysis;

public sealed record SectorDelta(int SectorNumber, double DeltaSec);

public sealed record LapComparison
{
    public double LapTimeSec { get; init; }
    public double ReferenceLapTimeSec { get; init; }
    public double DeltaSec { get; init; }
    public SectorDelta[] Sectors { get; init; } = Array.Empty<SectorDelta>();
    public int? WorstSector { get; init; }
    public double WorstSectorDeltaSec { get; init; }
    public int? WorstPointPct { get; init; }
    public double WorstPointSpeedLossKmh { get; init; }
    public double? BrakeEarlierMeters { get; init; }
    public double? ThrottleLaterSec { get; init; }
}

public sealed record IdealLapResult
{
    public double IdealTimeSec { get; init; }
    public double[] BestSectorsSec { get; init; } = Array.Empty<double>();
    public int[] BestSectorFromLap { get; init; } = Array.Empty<int>();
    public bool HasData { get; init; }
}

/// <summary>Analise de pilotagem (docs/009): compara volumes de volta, setores e pontos do traçado.</summary>
public static class DrivingPerformanceAnalyzer
{
    public const double MinSpeedLossKmh = 2.0;

    public static LapComparison Compare(LapRecord reference, LapRecord lap)
    {
        var sectorCount = Math.Min(reference.SectorTimesSec.Length, lap.SectorTimesSec.Length);
        var sectors = new List<SectorDelta>();
        for (var i = 0; i < sectorCount; i++)
        {
            if (reference.SectorTimesSec[i] <= 0 || lap.SectorTimesSec[i] <= 0) continue;
            sectors.Add(new SectorDelta(i + 1, lap.SectorTimesSec[i] - reference.SectorTimesSec[i]));
        }

        SectorDelta? worst = null;
        foreach (var sector in sectors)
        {
            if (worst is null || sector.DeltaSec > worst.DeltaSec) worst = sector;
        }

        if (worst is not null && worst.DeltaSec <= 0.001) worst = null;   // nao perdeu tempo em setor nenhum

        var (from, to) = Range(reference, worst?.SectorNumber);
        int? worstPoint = null;
        var worstLoss = 0.0;
        for (var pct = from; pct <= to; pct++)
        {
            var a = reference.Point(pct);
            var b = lap.Point(pct);
            if (a is null || b is null) continue;
            var loss = a.SpeedKmh - b.SpeedKmh;
            if (loss > worstLoss)
            {
                worstLoss = loss;
                worstPoint = pct;
            }
        }

        if (worstPoint is not null && worstLoss < MinSpeedLossKmh) worstPoint = null;

        var (brakeMeters, throttleLater) = PhaseDeltas(reference, lap, from, to);

        return new LapComparison
        {
            LapTimeSec = lap.LapTimeSec,
            ReferenceLapTimeSec = reference.LapTimeSec,
            DeltaSec = lap.LapTimeSec - reference.LapTimeSec,
            Sectors = sectors.ToArray(),
            WorstSector = worst?.SectorNumber,
            WorstSectorDeltaSec = worst?.DeltaSec ?? 0,
            WorstPointPct = worstPoint,
            WorstPointSpeedLossKmh = worstPoint is null ? 0 : worstLoss,
            BrakeEarlierMeters = brakeMeters,
            ThrottleLaterSec = throttleLater,
        };
    }

    /// <summary>Volta ideal = soma do melhor tempo de cada setor entre as voltas validas.</summary>
    public static IdealLapResult IdealLap(IEnumerable<LapRecord> laps)
    {
        var valid = laps.Where(l => l.Valid && l.SectorTimesSec.Length > 0 && l.SectorTimesSec.All(s => s > 0)).ToList();
        if (valid.Count == 0) return new IdealLapResult { HasData = false };

        var count = valid.Max(l => l.SectorTimesSec.Length);
        var best = new double[count];
        var from = new int[count];
        for (var i = 0; i < count; i++)
        {
            best[i] = double.MaxValue;
            foreach (var lap in valid)
            {
                if (lap.SectorTimesSec.Length <= i) continue;
                if (lap.SectorTimesSec[i] >= best[i]) continue;
                best[i] = lap.SectorTimesSec[i];
                from[i] = lap.LapNumber;
            }
        }

        return new IdealLapResult
        {
            HasData = true,
            BestSectorsSec = best,
            BestSectorFromLap = from,
            IdealTimeSec = best.Sum(),
        };
    }

    /// <summary>Setor em que o piloto costuma perder mais tempo (media dos deltas contra a melhor volta).</summary>
    public static int? UsualWorstSector(IReadOnlyList<LapRecord> laps, LapRecord reference)
    {
        var valid = laps.Where(l => l.Valid && l.LapNumber != reference.LapNumber && l.SectorTimesSec.Length == reference.SectorTimesSec.Length).ToList();
        if (valid.Count == 0) return null;

        var sums = new double[reference.SectorTimesSec.Length];
        foreach (var lap in valid)
        {
            for (var i = 0; i < sums.Length; i++)
            {
                sums[i] += lap.SectorTimesSec[i] - reference.SectorTimesSec[i];
            }
        }

        var worstSector = -1;
        var worstAverage = 0.0;
        for (var i = 0; i < sums.Length; i++)
        {
            var average = sums[i] / valid.Count;
            if (average > worstAverage)
            {
                worstAverage = average;
                worstSector = i;
            }
        }

        return worstSector < 0 ? null : worstSector + 1;
    }

    public static LapRecord? BestValid(IEnumerable<LapRecord> laps) =>
        laps.Where(l => l.Valid && l.LapTimeSec > 0).OrderBy(l => l.LapTimeSec).FirstOrDefault();

    private static (int From, int To) Range(LapRecord lap, int? sectorNumber)
    {
        if (sectorNumber is not { } number || lap.SectorStarts.Length <= number - 1) return (0, 100);
        var from = (int)Math.Ceiling(lap.SectorStarts[number - 1] * 100);
        var to = number < lap.SectorStarts.Length ? (int)Math.Floor(lap.SectorStarts[number] * 100) : 100;
        return (Math.Clamp(from, 0, 100), Math.Clamp(to, from, 100));
    }

    private static (double? BrakeEarlierMeters, double? ThrottleLaterSec) PhaseDeltas(LapRecord reference, LapRecord lap, int from, int to)
    {
        var trackMeters = (lap.TrackLengthKm > 0 ? lap.TrackLengthKm : 4.3) * 1000.0;

        var refBrake = FirstPct(reference, from, to, p => p.Brake > 0.15);
        var lapBrake = FirstPct(lap, from, to, p => p.Brake > 0.15);
        double? brakeEarlier = null;
        if (refBrake is not null && lapBrake is not null)
        {
            brakeEarlier = (refBrake.Value - lapBrake.Value) / 100.0 * trackMeters;
        }

        double? throttleLater = null;
        var refTime = ThrottleResume(reference, from, to, out var refPct);
        var lapTime = ThrottleResume(lap, from, to, out var lapPct);
        if (refTime is not null && lapTime is not null && refPct is not null && lapPct is not null)
        {
            throttleLater = lapTime.Value - refTime.Value;
        }

        return (brakeEarlier, throttleLater);
    }

    private static int? FirstPct(LapRecord lap, int from, int to, Func<LapPoint, bool> predicate)
    {
        for (var pct = from; pct <= to; pct++)
        {
            if (lap.Point(pct) is { } point && predicate(point)) return pct;
        }

        return null;
    }

    /// <summary>Tempo (na volta) em que o piloto volta a acelerar por completo depois do ponto mais lento.</summary>
    private static double? ThrottleResume(LapRecord lap, int from, int to, out int? pct)
    {
        pct = null;
        int? apex = null;
        var minSpeed = double.MaxValue;
        for (var p = from; p <= to; p++)
        {
            if (lap.Point(p) is { } point && point.SpeedKmh < minSpeed)
            {
                minSpeed = point.SpeedKmh;
                apex = p;
            }
        }

        if (apex is null) return null;
        for (var p = apex.Value; p <= to; p++)
        {
            if (lap.Point(p) is { } point && point.Throttle > 0.9)
            {
                pct = p;
                return point.TimeSec;
            }
        }

        return null;
    }
}
