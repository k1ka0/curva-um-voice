namespace iRacingAssist.Core.Analysis;

/// <summary>Resumo do historico guardado para este carro nesta pista (docs/013).</summary>
public sealed record LapHistorySummary
{
    /// <summary>Voltas guardadas (validas ou nao) para carro + pista.</summary>
    public int Laps { get; init; }

    public double? BestLapSec { get; init; }
    public DateTimeOffset? BestLapAt { get; init; }
    public double? AverageFuelPerLap { get; init; }
    public int? WorstSectorUsually { get; init; }
    public int? SectorCount { get; init; }
}
