namespace iRacingAssist.Core.Commands;

public enum EngineerIntent
{
    Unknown,
    GetFuelLevel,
    GetAutonomy,
    CanFinishRace,
    GetFuelToEnd,

    /// <summary>Quanto economizar por volta para terminar sem parar.</summary>
    FuelSaving,
    GetLapTimes,
    GetSessionInfo,
    GetPosition,
    GetBoxStatus,
    Help,

    /// <summary>Comando de box resolvido por CarCommandParser e entregue ao dispatcher.</summary>
    CarCommand,

    /// <summary>Mensagem de chat (atalho AutoChatStr) resolvida pela biblioteca de macros.</summary>
    ChatCommand,

    /// <summary>Nao existe comando documentado na SDK (farol, limpador...).</summary>
    VehicleControlUnsupported,
}
