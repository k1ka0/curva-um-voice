using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Telemetry;

/// <summary>
/// Fonte de demonstracao: gera uma corrida plausivel (Interlagos, 12 voltas,
/// 2,4 L por volta) sem o iRacing aberto, e aceita comandos de box num estado interno
/// (assim a confirmacao por PitSvFlags/PitSvFuel funciona tambem no modo demo).
/// SEMPRE marcada como DEMO na interface.
/// </summary>
public sealed class SimulatedTelemetrySource : ITelemetrySource, ICarCommandSender
{
    private readonly Func<DateTime> _clock;
    private readonly DateTime _start;

    private int _pitFlags;
    private double _pitFuel;
    private int _tireCompound;
    private readonly object _pitSync = new();

    public const double LapSeconds = 93.0;
    public const double FuelPerLap = 2.4;
    public const double StartFuelLiters = 28.0;
    public const int TotalLaps = 12;
    public const double TrackLengthKm = 4.309;
    public const double TankLiters = 46.0;
    private static readonly double[] SimSectors = { 0.0, 1.0 / 3.0, 2.0 / 3.0 };

    public SimulatedTelemetrySource(double timeScale = 1.0) : this(() => DateTime.UtcNow, timeScale)
    {
    }

    /// <summary>Relogio injetavel para testes deterministicos.</summary>
    public SimulatedTelemetrySource(Func<DateTime> clock, double timeScale = 1.0)
    {
        _clock = clock;
        _start = clock();
        TimeScale = timeScale;
    }

    public double TimeScale { get; }
    public SourceMode Mode => SourceMode.Demo;
    public bool IsDemo => true;

    public TelemetrySnapshot Read()
    {
        var elapsed = (_clock() - _start).TotalSeconds * TimeScale;
        var raceSeconds = elapsed % (TotalLaps * LapSeconds);

        var lap = (int)(raceSeconds / LapSeconds) + 1;
        var tInLap = raceSeconds - (lap - 1) * LapSeconds;
        var pct = tInLap / LapSeconds;

        var fuel = Math.Max(0, StartFuelLiters - FuelPerLap * (raceSeconds / LapSeconds));

        var speed = 185 + 75 * Math.Sin(2 * Math.PI * 3 * pct) + 25 * Math.Sin(2 * Math.PI * 7 * pct);
        speed = Math.Max(60, speed);
        var gear = speed switch
        {
            < 90 => 2,
            < 130 => 3,
            < 170 => 4,
            < 210 => 5,
            _ => 6,
        };

        var throttle = Math.Clamp(0.55 + 0.45 * Math.Sin(2 * Math.PI * 3 * pct - 0.6), 0, 1);
        var brake = Math.Clamp(-Math.Sin(2 * Math.PI * 3 * pct - 0.2) * 1.1, 0, 1);

        var lastLap = 93.104 + 0.05 * Math.Sin(raceSeconds * 0.013);
        var bestLap = Math.Min(lastLap, 92.901);
        var sessionTimeRemain = TotalLaps * LapSeconds - raceSeconds;

        int flags;
        double pitFuel;
        lock (_pitSync)
        {
            flags = _pitFlags;
            pitFuel = _pitFuel;
        }

        return new TelemetrySnapshot
        {
            Mode = SourceMode.Demo,
            Timestamp = DateTimeOffset.Now,
            TrackName = "Autódromo José Carlos Pace",
            CarName = "Ferrari 488 GT3 Evo 2020",
            SessionKind = SessionKind.Race,
            SessionType = "Race",
            SpeedKmh = speed,
            Rpm = 4200 + gear * 900 + 600 * Math.Abs(Math.Sin(2 * Math.PI * 5 * pct)),
            Gear = gear,
            Throttle = throttle,
            Brake = brake,
            FuelLiters = fuel,
            FuelPct = fuel / TankLiters,
            FuelUsePerHour = FuelPerLap / LapSeconds * 3600.0,
            FuelTankMaxLiters = TankLiters,
            TrackTempC = 34.0,
            AirTempC = 27.0,
            LatAccel = 12.0 * Math.Sin(2 * Math.PI * 5 * pct),
            LongAccel = brake > 0.2 ? -8.0 : (throttle > 0.5 ? 3.0 : 0.0),
            SteeringRad = 0.42 * Math.Sin(2 * Math.PI * 5 * pct),
            Lat = 23.7036 + 0.0075 * Math.Sin(2 * Math.PI * pct) + 0.0018 * Math.Sin(2 * Math.PI * 3 * pct),
            Lon = -46.6997 + 0.0110 * Math.Cos(2 * Math.PI * pct) + 0.0022 * Math.Sin(2 * Math.PI * 2 * pct),
            OilPress = 480.0,
            WaterTempC = 92.0,
            OilTempC = 104.0,
            TrackWetness = 1,
            Precipitation = 0.0,
            Lap = lap,
            LapDistPct = pct,
            LapCurrentSec = tInLap,
            LapLastSec = lastLap,
            LapBestSec = bestLap,
            Position = 4,
            ClassPosition = 4,
            TotalCars = 12,
            SessionTimeSec = raceSeconds,
            SessionTimeRemainSec = sessionTimeRemain,
            SessionLapsRemain = TotalLaps - lap + 1,
            SessionLapsRemainEx = TotalLaps - lap + 1,
            SessionLapsTotal = TotalLaps,
            OnTrack = true,
            OnPitRoad = false,
            InGarage = false,
            Flags = FlagNames.Green,
            PitSvcFlags = flags,
            PitSvcFuelLiters = pitFuel,
            FastRepairAvailable = 1,
            TireCompound = _tireCompound,
            EngineWarnings = 0,
            TrackLengthKm = TrackLengthKm,
            SectorStartPcts = SimSectors,
        };
    }

    // --- ICarCommandSender: o "simulador" interno aplica o comando no estado que o Read() devolve ---

    public bool SendPitCommand(CarCommandKind kind, int value)
    {
        lock (_pitSync)
        {
            switch (kind)
            {
                case CarCommandKind.Clear:
                    _pitFlags = 0;
                    _pitFuel = 0;
                    break;
                case CarCommandKind.Windshield:
                    _pitFlags |= PitServiceFlags.Windshield;
                    break;
                case CarCommandKind.ClearWindshield:
                    _pitFlags &= ~PitServiceFlags.Windshield;
                    break;
                case CarCommandKind.Fuel:
                    _pitFlags |= PitServiceFlags.Fuel;
                    _pitFuel = value;
                    break;
                case CarCommandKind.ClearFuel:
                    _pitFlags &= ~PitServiceFlags.Fuel;
                    _pitFuel = 0;
                    break;
                case CarCommandKind.LeftFront:
                    _pitFlags |= PitServiceFlags.LeftFront;
                    break;
                case CarCommandKind.RightFront:
                    _pitFlags |= PitServiceFlags.RightFront;
                    break;
                case CarCommandKind.LeftRear:
                    _pitFlags |= PitServiceFlags.LeftRear;
                    break;
                case CarCommandKind.RightRear:
                    _pitFlags |= PitServiceFlags.RightRear;
                    break;
                case CarCommandKind.ClearTires:
                    _pitFlags &= ~PitServiceFlags.TiresMask;
                    break;
                case CarCommandKind.FastRepair:
                    _pitFlags |= PitServiceFlags.FastRepair;
                    break;
                case CarCommandKind.ClearFastRepair:
                    _pitFlags &= ~PitServiceFlags.FastRepair;
                    break;
                case CarCommandKind.TireCompound:
                    _tireCompound = value;
                    break;
            }
        }

        return true;
    }

    public bool SendChatMacro(int zeroBasedSlot) => zeroBasedSlot is >= 0 and < 15;

    // no modo demonstracao os comandos de telemetria/texturas sao aceitos e registrados no estado interno
    public bool SendTelemCommand(int mode)
    {
        lock (_pitSync)
        {
            DemoTelemRecording = mode is 1 or 2;
        }

        return mode is 0 or 1 or 2;
    }

    public bool SendReloadTextures(int mode, int carIndex = 0) => true;

    /// <summary>Estado da "gravacao de telemetria" no modo demo (start/stop de TelemCommand).</summary>
    public bool DemoTelemRecording { get; private set; }
}
