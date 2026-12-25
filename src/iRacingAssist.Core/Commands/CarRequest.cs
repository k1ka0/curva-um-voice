namespace iRacingAssist.Core.Commands;

/// <summary>Comandos de box que alteram o estado do iRacing (via broadcast oficial).</summary>
public enum CarRequestKind
{
    None,
    FuelExact,
    FuelToFinish,
    FillTank,
    ClearFuel,
    Tires,
    ClearTires,
    TireCompound,
    FastRepairOn,
    FastRepairOff,
    WindshieldOn,
    WindshieldOff,
    ClearAll,
    ChatMacro,

    /// <summary>Comandos do SDK fora do box: gravacao de telemetria (.ibt) e recarregar texturas.</summary>
    TelemetryStart,
    TelemetryStop,
    ReloadTextures,
}

/// <summary>Conjunto de pneus a trocar.</summary>
[Flags]
public enum TireSet
{
    None = 0,
    LeftFront = 1,
    RightFront = 2,
    LeftRear = 4,
    RightRear = 8,
    Front = LeftFront | RightFront,
    Rear = LeftRear | RightRear,
    Left = LeftFront | LeftRear,
    Right = RightFront | RightRear,
    All = LeftFront | RightFront | LeftRear | RightRear,
}

public enum ChatMacroKind
{
    None,
    PittingIn,
    PittingOut,
    PassLeft,
    PassRight,
    Sorry,
    Thanks,
    YoureWelcome,
    Ok,
    GoodLuck,
    GoodRace,
}

/// <summary>Pedido estruturado do piloto (o interpretador nunca executa nada por conta propria).</summary>
public sealed record CarRequest
{
    public CarRequestKind Kind { get; init; } = CarRequestKind.None;
    public int Liters { get; init; }
    public TireSet Tires { get; init; }
    public int PressureKpa { get; init; }
    public int CompoundIndex { get; init; }
    public ChatMacroKind Chat { get; init; } = ChatMacroKind.None;
    public string Description { get; init; } = "";

    public bool IsChat => Kind == CarRequestKind.ChatMacro;
}
