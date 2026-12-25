namespace iRacingAssist.Core.Analysis;

/// <summary>Amostra densa da volta (gravada a cada quadro enquanto o carro esta na pista).</summary>
public sealed record TraceSample(
    double TimeSec,
    double Pct,
    double SpeedKmh,
    double Brake,
    double Throttle,
    double SteerRad,
    int Gear,
    double LatG,
    double LongG,
    double LatDeg,
    double LonDeg);

/// <summary>Freada/curva detectada numa volta, com as medidas que o piloto entende.</summary>
public sealed record CornerStat
{
    public int Index { get; init; }
    public bool HasBraking { get; init; } = true;
    public double StartPct { get; init; }
    public double BrakeStartPct { get; init; }
    public double BrakeStartMeters { get; init; }
    public double BrakeStartSpeedKmh { get; init; }
    public double BrakeTimeSec { get; init; }
    public double MaxBrake { get; init; }
    public double BrakeAtApex { get; init; }
    public double EntryPct { get; init; }
    public double EntrySpeedKmh { get; init; }
    public double ApexPct { get; init; }
    public double ApexSpeedKmh { get; init; }
    public double ExitPct { get; init; }
    public double ExitSpeedKmh { get; init; }
    public double ThrottlePickupMeters { get; init; }
    public double TimeSec { get; init; }
    public double EntryLatG { get; init; }
    public double ExitLongG { get; init; }
}

/// <summary>Comparação de uma curva entre a volta de referência e outra volta.</summary>
public sealed record CornerDelta
{
    public int CornerIndex { get; init; }
    public double ApexPct { get; init; }
    public CornerStat Reference { get; init; } = new();
    public CornerStat? Lap { get; init; }
    public bool Matched => Lap is not null;
    public double DeltaTimeSec { get; init; }
    public double DeltaBrakeStartMeters { get; init; }
    public double DeltaEntryKmh { get; init; }
    public double DeltaApexKmh { get; init; }
    public double DeltaExitKmh { get; init; }
    public double DeltaThrottlePickupM { get; init; }
    public string Note { get; init; } = "";
}

/// <summary>Melhor tempo por curva entre as voltas da sessão.</summary>
public sealed record CornerBest(int CornerIndex, double ApexPct, double BestTimeSec, int LapNumber, double ApexSpeedKmh, double ExitSpeedKmh);

/// <summary>
/// Análise por curva (só leitura de telemetria): detecta as freadas, mede freada, entrada,
/// ápice, saída e tempo do trecho, e compara voltas. Inspirado nas métricas usadas por
/// ferramentas de análise de telemetria (brake point, min speed, entry/exit speed,
/// throttle pickup, delta por curva).
/// </summary>
public static class CornerAnalyzer
{
    public const double BrakeThreshold = 0.10;
    private const double BrakeReleaseThreshold = 0.05;
    private const double FullThrottle = 0.97;

    public static double PctDistance(double a, double b)
    {
        var d = Math.Abs(a - b);
        return d > 0.5 ? 1.0 - d : d;
    }

    /// <summary>Distância andando para a frente de <paramref name="from"/> até <paramref name="to"/> (0..1).</summary>
    public static double PctForward(double from, double to) => ((to - from) % 1.0 + 1.0) % 1.0;

    public static IReadOnlyList<CornerStat> Analyze(IReadOnlyList<TraceSample> trace, double trackLengthKm, double lapTimeSec = 0)
    {
        var corners = new List<CornerStat>();
        var n = trace.Count;
        if (n < 20 || trackLengthKm <= 0) return corners;
        var trackMeters = trackLengthKm * 1000.0;

        var i = 0;
        while (i < n - 3)
        {
            if (trace[i].Brake <= BrakeThreshold)
            {
                i++;
                continue;
            }

            var start = i;
            var release = FindRelease(trace, start);
            var apexLimit = Math.Min(n - 1, Math.Max(release, start + 4) + Math.Max(4, n / 16));
            var apex = start;
            for (var j = start; j <= apexLimit; j++)
            {
                if (trace[j].SpeedKmh < trace[apex].SpeedKmh) apex = j;
            }

            // a zona da curva acaba na proxima freada, ao fim de um trecho limite depois do apice,
            // ou quando o acelerador volta a 100% com o carro ja quase reto
            var nextBrake = FindNextBrakingStart(trace, apex, start);
            var exitLimit = Math.Min(n - 1, nextBrake < 0 ? n - 1 : nextBrake - 1);
            // teto de 12 s depois do apice (para o volante; se a volta trocar de volta o tempo reseta e para)
            var apexTime = trace[apex].TimeSec;
            var capped = apex;
            while (capped < exitLimit && trace[capped + 1].TimeSec >= trace[capped].TimeSec - 0.0001 && trace[capped + 1].TimeSec - apexTime <= 12.0)
            {
                capped++;
            }

            exitLimit = capped;

            var zoneMaxSteer = 0.0;
            for (var j = start; j <= Math.Min(n - 1, apex + 5); j++) zoneMaxSteer = Math.Max(zoneMaxSteer, Math.Abs(trace[j].SteerRad));
            var steerStraight = Math.Max(0.08, zoneMaxSteer * 0.30);

            var exit = -1;
            for (var j = apex + 1; j <= exitLimit; j++)
            {
                if (trace[j].Throttle >= FullThrottle && trace[j].SpeedKmh >= trace[apex].SpeedKmh && Math.Abs(trace[j].SteerRad) <= steerStraight)
                {
                    exit = j;
                    break;
                }
            }

            if (exit < 0)
            {
                for (var j = apex + 1; j <= exitLimit; j++)
                {
                    if (trace[j].Throttle >= FullThrottle && trace[j].SpeedKmh >= trace[apex].SpeedKmh)
                    {
                        exit = j;
                        break;
                    }
                }
            }

            if (exit < 0)
            {
                // sem acelerador cheio antes do fim da zona: saida = ponto mais rapido depois do apice
                exit = apex;
                for (var j = apex + 1; j <= exitLimit; j++)
                {
                    if (trace[j].SpeedKmh >= trace[exit].SpeedKmh) exit = j;
                }
            }

            if (exit <= apex || exit - start < 4)
            {
                // freada curtinha demais (toque no freio): ignora e segue
                i = Math.Max(i + 1, apex + 2);
                continue;
            }

            var first = trace[start];
            var peak = first;
            var peakEnd = Math.Max(release, apex);
            for (var j = start; j <= peakEnd && j < n; j++)
            {
                if (trace[j].Brake > peak.Brake) peak = trace[j];
            }

            if (peak.Brake < 0.15)
            {
                i = exit + 1;
                continue;
            }

            var apexSample = trace[apex];
            var exitSample = trace[exit];
            var entryIdx = release <= apex ? release : apex;
            var entrySample = trace[entryIdx];

            var duration = exitSample.TimeSec - first.TimeSec;
            if (duration <= 0 && lapTimeSec > 0) duration += lapTimeSec;

            var brakeTime = trace[release].TimeSec - first.TimeSec;
            if (brakeTime <= 0 && release > start && lapTimeSec > 0 && trace[release].TimeSec < first.TimeSec) brakeTime += lapTimeSec;

            var pickupMeters = 0.0;
            if (apexSample.Throttle < 0.90)
            {
                pickupMeters = PctForward(apexSample.Pct, exitSample.Pct) * trackMeters;
                for (var j = apex + 1; j <= exit && j < n; j++)
                {
                    if (trace[j].Throttle >= 0.90)
                    {
                        pickupMeters = PctForward(apexSample.Pct, trace[j].Pct) * trackMeters;
                        break;
                    }
                }
            }

            double latSum = 0;
            var latCount = 0;
            for (var j = entryIdx; j <= apex; j++)
            {
                latSum += Math.Abs(trace[j].LatG);
                latCount++;
            }

            double longSum = 0;
            var longCount = 0;
            for (var j = apex; j <= exit; j++)
            {
                longSum += trace[j].LongG;
                longCount++;
            }

            corners.Add(new CornerStat
            {
                Index = corners.Count + 1,
                StartPct = first.Pct,
                BrakeStartPct = first.Pct,
                BrakeStartMeters = first.Pct * trackMeters,
                BrakeStartSpeedKmh = first.SpeedKmh,
                BrakeTimeSec = Math.Max(0, brakeTime),
                MaxBrake = peak.Brake,
                BrakeAtApex = apex >= start && apex < n ? trace[apex].Brake : 0,
                EntryPct = entrySample.Pct,
                EntrySpeedKmh = entrySample.SpeedKmh,
                ApexPct = apexSample.Pct,
                ApexSpeedKmh = apexSample.SpeedKmh,
                ExitPct = exitSample.Pct,
                ExitSpeedKmh = exitSample.SpeedKmh,
                ThrottlePickupMeters = Math.Max(0, pickupMeters),
                TimeSec = Math.Max(0, duration),
                EntryLatG = latCount > 0 ? latSum / latCount : 0,
                ExitLongG = longCount > 0 ? longSum / longCount : 0,
            });

            i = exit + 3;
        }

        return corners;
    }

    /// <summary>Primeiro ponto depois de <paramref name="from"/> em que uma nova freada comeca (freio sobe depois de solto).</summary>
    private static int FindNextBrakingStart(IReadOnlyList<TraceSample> trace, int from, int start)
    {
        var n = trace.Count;
        var lowRun = 0;
        for (var j = from + 1; j < n; j++)
        {
            if (trace[j].Brake <= BrakeReleaseThreshold)
            {
                lowRun++;
                continue;
            }

            if (trace[j].Brake > BrakeThreshold && lowRun >= 4) return j;
            lowRun = 0;
        }

        return -1;
    }

    private static int FindRelease(IReadOnlyList<TraceSample> trace, int start)
    {
        var n = trace.Count;
        for (var k = start + 1; k < n; k++)
        {
            if (trace[k].Brake >= BrakeReleaseThreshold) continue;
            var run = 0;
            for (var j = k; j < n && trace[j].Brake < BrakeReleaseThreshold; j++) run++;
            if (run >= 12) return k;
        }

        return n - 1;
    }

    /// <summary>Compara a volta com a referência (normalmente a melhor da sessão), curva a curva.</summary>
    public static IReadOnlyList<CornerDelta> Compare(LapRecord reference, LapRecord lap)
    {
        var result = new List<CornerDelta>();
        if (reference.Corners.Length == 0) return result;
        var used = new HashSet<int>();
        foreach (var corner in reference.Corners)
        {
            CornerStat? match = null;
            var bestDistance = double.MaxValue;
            for (var j = 0; j < lap.Corners.Length; j++)
            {
                if (used.Contains(j)) continue;
                var distance = PctDistance(corner.ApexPct, lap.Corners[j].ApexPct);
                if (distance < 0.035 && distance < bestDistance)
                {
                    bestDistance = distance;
                    match = lap.Corners[j];
                }
            }

            if (match is not null)
            {
                for (var j = 0; j < lap.Corners.Length; j++)
                {
                    if (ReferenceEquals(lap.Corners[j], match)) used.Add(j);
                }
            }

            result.Add(BuildDelta(corner, match));
        }

        return result;
    }

    private static CornerDelta BuildDelta(CornerStat reference, CornerStat? lap)
    {
        if (lap is null)
        {
            return new CornerDelta
            {
                CornerIndex = reference.Index,
                ApexPct = reference.ApexPct,
                Reference = reference,
                Note = "curva não registrada nesta volta",
            };
        }

        var deltaTime = lap.TimeSec - reference.TimeSec;
        var deltaBrake = lap.BrakeStartMeters - reference.BrakeStartMeters;
        var deltaApex = lap.ApexSpeedKmh - reference.ApexSpeedKmh;
        var deltaExit = lap.ExitSpeedKmh - reference.ExitSpeedKmh;
        var deltaEntry = lap.EntrySpeedKmh - reference.EntrySpeedKmh;
        var deltaPickup = lap.ThrottlePickupMeters - reference.ThrottlePickupMeters;

        var notes = new List<string>();
        if (deltaBrake < -4) notes.Add($"freou {Math.Abs(deltaBrake):0} m mais cedo");
        else if (deltaBrake > 4) notes.Add($"freou {deltaBrake:0} m mais tarde");
        if (deltaApex < -1.5) notes.Add($"ápice {Math.Abs(deltaApex):0} km/h mais lento");
        else if (deltaApex > 1.5) notes.Add($"ápice {deltaApex:0} km/h mais rápido");
        if (deltaExit < -2) notes.Add($"saída {Math.Abs(deltaExit):0} km/h mais lenta");
        else if (deltaExit > 2) notes.Add($"saída {deltaExit:0} km/h mais rápida");
        if (deltaPickup > 3) notes.Add($"acelerou {deltaPickup:0} m depois");
        else if (deltaPickup < -3) notes.Add($"acelerou {Math.Abs(deltaPickup):0} m antes");
        if (notes.Count == 0) notes.Add(deltaTime > 0 ? "praticamente igual, mas um pouco mais lento" : "praticamente igual");

        return new CornerDelta
        {
            CornerIndex = reference.Index,
            ApexPct = reference.ApexPct,
            Reference = reference,
            Lap = lap,
            DeltaTimeSec = deltaTime,
            DeltaBrakeStartMeters = deltaBrake,
            DeltaEntryKmh = deltaEntry,
            DeltaApexKmh = deltaApex,
            DeltaExitKmh = deltaExit,
            DeltaThrottlePickupM = deltaPickup,
            Note = string.Join(", ", notes),
        };
    }

    /// <summary>Melhor tempo de cada trecho (curva) entre as voltas válidas e de qual volta saiu.</summary>
    public static IReadOnlyList<CornerBest> BestPerCorner(IReadOnlyList<LapRecord> laps)
    {
        var valid = laps.Where(l => l.Valid && l.LapTimeSec > 0 && l.Corners.Length > 0).OrderBy(l => l.LapTimeSec).ToList();
        if (valid.Count == 0) return Array.Empty<CornerBest>();

        var reference = valid[0];
        var list = new List<CornerBest>();
        foreach (var corner in reference.Corners)
        {
            var best = new CornerBest(corner.Index, corner.ApexPct, corner.TimeSec, reference.LapNumber, corner.ApexSpeedKmh, corner.ExitSpeedKmh);
            foreach (var lap in valid.Skip(1))
            {
                foreach (var candidate in lap.Corners)
                {
                    if (PctDistance(corner.ApexPct, candidate.ApexPct) > 0.035) continue;
                    if (candidate.TimeSec > 0 && (best.BestTimeSec <= 0 || candidate.TimeSec < best.BestTimeSec))
                    {
                        best = new CornerBest(corner.Index, corner.ApexPct, candidate.TimeSec, lap.LapNumber, candidate.ApexSpeedKmh, candidate.ExitSpeedKmh);
                    }
                }
            }

            list.Add(best);
        }

        return list;
    }
}
