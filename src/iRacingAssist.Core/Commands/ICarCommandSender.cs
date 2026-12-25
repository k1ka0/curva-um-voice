namespace iRacingAssist.Core.Commands;

/// <summary>Envio bruto dos comandos ao simulador. Live = broadcast oficial; demo = simulador interno.</summary>
public interface ICarCommandSender
{
    bool IsDemo { get; }

    /// <summary>irsdk_BroadcastPitCommand: kind no vocabulario do iRacing, value = litros / kPa / composto.</summary>
    bool SendPitCommand(CarCommandKind kind, int value);

    /// <summary>Atalho de chat do iRacing (AutoChatStr1..15), indice zero-based 0..14.</summary>
    bool SendChatMacro(int zeroBasedSlot);

    /// <summary>irsdk_BroadcastTelemCommand (10): 0 = parar, 1 = iniciar, 2 = reiniciar a gravacao de telemetria (.ibt).</summary>
    bool SendTelemCommand(int mode);

    /// <summary>irsdk_BroadcastReloadTextures (7): 0 = recarregar tudo, 1 = so o carro (carIdx).</summary>
    bool SendReloadTextures(int mode, int carIndex = 0);
}

/// <summary>Valores de irsdk_PitCommandMode (broadcast de pit).</summary>
public enum CarCommandKind
{
    Clear = 0,
    Windshield = 1,
    Fuel = 2,
    LeftFront = 3,
    RightFront = 4,
    LeftRear = 5,
    RightRear = 6,
    ClearTires = 7,
    FastRepair = 8,
    ClearWindshield = 9,
    ClearFastRepair = 10,
    ClearFuel = 11,
    TireCompound = 12,
}
