namespace iRacingAssist.Core.Analysis;

/// <summary>Amostra da volta num ponto do traçado (pct = 0..100 do LapDistPct).</summary>
public sealed record LapPoint(int Pct, double SpeedKmh, double Throttle, double Brake, int Gear, double TimeSec);

/// <summary>Volta completa: tempo oficial, setores e o perfil em 101 pontos.</summary>
public sealed record LapRecord
{
    public int LapNumber { get; init; }
    public double LapTimeSec { get; init; }
    public bool Valid { get; init; } = true;
    public double? FuelUsedLiters { get; init; }
    public double TrackLengthKm { get; init; }
    public LapPoint[] Points { get; init; } = Array.Empty<LapPoint>();
    public double[] SectorTimesSec { get; init; } = Array.Empty<double>();
    public double[] SectorStarts { get; init; } = Array.Empty<double>();
    public DateTimeOffset RecordedAt { get; init; } = DateTimeOffset.Now;

    /// <summary>Traço denso da volta (reduzido para ate ~500 pontos) — usado nos graficos e na analise.</summary>
    public TraceSample[] Trace { get; init; } = Array.Empty<TraceSample>();

    /// <summary>Freadas/curvas detectadas nesta volta (calculadas sobre o traço bruto, antes de reduzir).</summary>
    public CornerStat[] Corners { get; init; } = Array.Empty<CornerStat>();

    public bool HasTrace => Trace.Length >= 20;

    public static double[] DefaultSectors { get; } = { 0.0, 1.0 / 3.0, 2.0 / 3.0 };

    public LapPoint? Point(int pct)
    {
        foreach (var point in Points)
        {
            if (point.Pct == pct) return point;
        }

        return null;
    }

    public bool HasProfile => Points.Length >= 101 && SectorTimesSec.Length >= 2;
}
