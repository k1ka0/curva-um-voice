namespace iRacingAssist.Core.Telemetry;

public enum SessionKind
{
    Unknown,
    Practice,
    Qualify,
    Race,
    Warmup,
    Test,
}

public enum SourceMode
{
    Disconnected,
    IRacing,
    Demo,
    Ibt,
}

/// <summary>
/// Leitura instantanea do simulador. Todo campo e anulavel porque a SDK nao
/// garante a mesma variavel para todo carro, sessao e versao.
/// </summary>
public sealed record TelemetrySnapshot
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public SourceMode Mode { get; init; } = SourceMode.Disconnected;

    // Sessao
    public string TrackName { get; init; } = "";
    public string CarName { get; init; } = "";
    public SessionKind SessionKind { get; init; } = SessionKind.Unknown;
    public string SessionType { get; init; } = "";

    // Veiculo
    public double? SpeedKmh { get; init; }
    public double? Rpm { get; init; }
    public double? Gear { get; init; }
    public double? Throttle { get; init; }
    public double? Brake { get; init; }
    public double? FuelLiters { get; init; }
    public double? FuelPct { get; init; }
    public double? FuelUsePerHour { get; init; }
    public double? FuelTankMaxLiters { get; init; }
    public double? TrackTempC { get; init; }
    public double? AirTempC { get; init; }
    public double? LatAccel { get; init; }
    public double? LongAccel { get; init; }

    /// <summary>Ângulo do volante em radianos (SteeringWheelAngle).</summary>
    public double? SteeringRad { get; init; }

    /// <summary>Posição no mundo em graus (Lat/Lon da SDK) — usada para desenhar o traçado da pista.</summary>
    public double? Lat { get; init; }
    public double? Lon { get; init; }
    public double? OilPress { get; init; }
    public double? WaterTempC { get; init; }
    public double? OilTempC { get; init; }

    // Clima
    public int? TrackWetness { get; init; }
    public double? Precipitation { get; init; }

    // Volta e corrida
    public int? Lap { get; init; }
    public double? LapDistPct { get; init; }
    public double? LapCurrentSec { get; init; }
    public double? LapLastSec { get; init; }
    public double? LapBestSec { get; init; }
    public int? Position { get; init; }
    public int? ClassPosition { get; init; }
    public int? TotalCars { get; init; }
    public double? SessionTimeSec { get; init; }
    public double? SessionTimeRemainSec { get; init; }
    public int? SessionLapsRemain { get; init; }
    public int? SessionLapsRemainEx { get; init; }
    public int? SessionLapsTotal { get; init; }

    // Estado
    public bool OnTrack { get; init; }
    public bool OnPitRoad { get; init; }
    public bool InGarage { get; init; }
    public uint Flags { get; init; }
    public int? PitSvcFlags { get; init; }
    public double? PitSvcFuelLiters { get; init; }
    public int? FastRepairAvailable { get; init; }
    public int? TireCompound { get; init; }
    public int? EngineWarnings { get; init; }
    public double? TrackLengthKm { get; init; }

    /// <summary>Inicios oficiais dos setores (SplitTimeInfo.Sectors), em pct da volta. Null = usar tercos.</summary>
    public double[]? SectorStartPcts { get; init; }

    // --- Outros carros (arrays indexados por CarIdx) ---
    public int? PlayerCarIdx { get; init; }
    public double[]? CarIdxLapDistPct { get; init; }
    public double[]? CarIdxLastLapTime { get; init; }
    public int[]? CarIdxPosition { get; init; }
    public int[]? CarIdxClassPosition { get; init; }

    /// <summary>irsdk_TrkLoc: -1 fora do mundo, 0 fora da pista, 1 no box, 2 aproximando o box, 3 na pista.</summary>
    public int[]? CarIdxTrackSurface { get; init; }

    public bool[]? CarIdxOnPitRoad { get; init; }

    /// <summary>Tempo atras do lider (segundos) por carro — usado para o gap dos relativos.</summary>
    public double[]? CarIdxF2Time { get; init; }

    public string[]? CarIdxDriverName { get; init; }
    public string[]? CarIdxCarNumber { get; init; }
    public int[]? CarIdxClassId { get; init; }
    public int? PlayerClassId { get; init; }

    /// <summary>CarLeftRight da SDK: 0 desligado, 1 limpo, 2 carro a esquerda, 3 a direita, 4 dos dois lados, 5 dois a esquerda, 6 dois a direita.</summary>
    public int? CarLeftRight { get; init; }

    // --- Incidentes, dano e guincho ---
    public int? IncidentCount { get; init; }
    public int? IncidentLimit { get; init; }
    public double? PitRepairLeftSec { get; init; }
    public double? PitOptRepairLeftSec { get; init; }
    public double? TowTimeSec { get; init; }
}
