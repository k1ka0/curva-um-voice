namespace iRacingAssist.Core.Commands;

public enum EngineerIntent
{
    Unknown,
    GetFuelLevel,
    GetAutonomy,
    CanFinishRace,
    GetFuelToEnd,
    GetLapTimes,
    GetSessionInfo,
    GetPosition,
    Help,

    /// <summary>Reconhecido, mas ainda nao implementado nesta etapa do projeto.</summary>
    PitCommandUnsupported,

    /// <summary>Nao existe comando documentado na SDK (farol, limpador...).</summary>
    VehicleControlUnsupported,
}
