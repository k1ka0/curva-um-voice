using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Telemetry;

/// <summary>
/// Fonte de demonstracao: corrida longa em Interlagos (40 voltas de 93 s, 2,4 L/volta, 30 L iniciais,
/// tanque de 46 L) com janela de chuva (voltas 15 a 28) e paradas de box simuladas: quando ha um
/// pedido de box marcado e o combustivel esta acabando, o "piloto" entra no pit, abastece o que foi
/// pedido, troca os pneus e o servico e zerado (como o iRacing faz). Aceita comandos de box num
/// estado interno. SEMPRE marcada como DEMO na interface.
/// </summary>
public sealed class SimulatedTelemetrySource : ITelemetrySource, ICarCommandSender
{
    private readonly Func<DateTime> _clock;
    private readonly DateTime _start;

    private readonly object _pitSync = new();

    // box / servico pedido pelo piloto
    private int _pitFlags;
    private double _pitFuel;
    private int _tireCompound;

    // simulação da parada
    private int? _stopLap;
    private double _stopStartSec;
    private double _stopEndSec;

    // combustível no estilo "tanque atual": base + consumo desde a última parada
    private double _fuelBase = StartFuelLiters;
    private double _fuelBaseAtSec;
    private int _lastReadLap;
    private double _lastRaceSeconds = -1;

    public const double LapSeconds = 93.0;
    public const double FuelPerLap = 2.4;
    public const double StartFuelLiters = 30.0;
    public const int TotalLaps = 40;
    public const double TrackLengthKm = 4.309;
    public const double TankLiters = 46.0;
    public const double PitStopSeconds = 26.0;
    public const int WetFromLap = 15;
    public const int WetToLap = 24;      // depois ainda seca (25..28) antes de ficar seco
    public const int DryingToLap = 28;
    public const int DemoCarCount = 6;

    private sealed record DemoDriver(int CarIdx, string Name, string Number, double Offset, double Pace, int Side);

    // 5 "outros" carros para exercitar spotter e relativos: um mais rapido que passa pela esquerda,
    // um mais rapido a frente, um ao lado direito que cai para tras, um lento a frente (alcancado nas
    // primeiras voltas) e um atras. Ritmo 1.0 = a volta do piloto (93 s).
    private static readonly DemoDriver[] DemoDrivers =
    {
        new(0, "Você", "01", 0.0, 1.0, 0),
        new(1, "João Silva", "12", -0.020, 1.035, 2),
        new(2, "Bruno Costa", "3", 0.030, 1.02, 0),
        new(3, "Marcos Lima", "7", -0.002, 0.985, 3),
        new(4, "Ana Souza", "21", 0.35, 0.75, 0),
        new(5, "Pedro Rocha", "9", -0.15, 0.97, 0),
    };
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

    /// <summary>Clima da demo por volta: (umidade da pista, chuva, fator de velocidade/volta).</summary>
    public static (int Wetness, double Precip, double PaceFactor) WeatherForLap(int lap)
    {
        if (lap < WetFromLap) return (1, 0.0, 1.0);
        if (lap < WetFromLap + 2) return (4, 0.35, 0.97);
        if (lap <= WetToLap) return (6, 0.75, 0.86);
        if (lap <= DryingToLap) return (3, 0.10, 0.93);
        return (1, 0.0, 1.0);
    }

    public TelemetrySnapshot Read()
    {
        var elapsed = (_clock() - _start).TotalSeconds * TimeScale;
        var raceSeconds = elapsed % (TotalLaps * LapSeconds);

        var lap = (int)(raceSeconds / LapSeconds) + 1;
        var tInLap = raceSeconds - (lap - 1) * LapSeconds;
        var pct = tInLap / LapSeconds;

        var weather = WeatherForLap(lap);
        var pace = weather.PaceFactor;

        var speed = 185 + 75 * Math.Sin(2 * Math.PI * 3 * pct) + 25 * Math.Sin(2 * Math.PI * 7 * pct);
        speed = Math.Max(60, speed) * pace;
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

        var lastLap = (93.104 + 0.05 * Math.Sin(raceSeconds * 0.013)) / pace;
        const double bestLap = 92.901;

        // outros carros: progresso em voltas = voltas decorridas x ritmo + offset
        var raceLaps = raceSeconds / LapSeconds;
        var progress = new double[DemoDrivers.Length];
        for (var i = 0; i < DemoDrivers.Length; i++) progress[i] = raceLaps * DemoDrivers[i].Pace + DemoDrivers[i].Offset;
        var order = Enumerable.Range(0, DemoDrivers.Length).OrderByDescending(i => progress[i]).ToArray();
        var carPosition = new int[DemoDrivers.Length];
        for (var r = 0; r < order.Length; r++) carPosition[order[r]] = r + 1;
        var lapPct = new double[DemoDrivers.Length];
        var carLastLap = new double[DemoDrivers.Length];
        var carSurface = new int[DemoDrivers.Length];
        for (var i = 0; i < DemoDrivers.Length; i++)
        {
            var p0 = progress[i] % 1.0;
            if (p0 < 0) p0 += 1;
            lapPct[i] = p0;
            carLastLap[i] = i == 0 ? lastLap : 93.104 / DemoDrivers[i].Pace;
            carSurface[i] = 3;
        }

        if (lap is 2 or 3) carSurface[4] = 0;   // Ana Souza "sai da pista" nas voltas 2 e 3

        var leftRight = 1;
        var sawLeft = false;
        var sawRight = false;
        for (var i = 1; i < DemoDrivers.Length; i++)
        {
            if (carSurface[i] != 3 || DemoDrivers[i].Side == 0) continue;
            var d = lapPct[i] - lapPct[0];
            if (d > 0.5) d -= 1;
            if (d < -0.5) d += 1;
            if (Math.Abs(d) * TrackLengthKm > 0.012) continue;   // ~12 m: ao lado
            if (DemoDrivers[i].Side == 2) sawLeft = true;
            if (DemoDrivers[i].Side == 3) sawRight = true;
        }

        if (sawLeft && sawRight) leftRight = 4;
        else if (sawLeft) leftRight = 2;
        else if (sawRight) leftRight = 3;

        var leaderProgress = progress.Max();
        var carF2 = new double[DemoDrivers.Length];
        for (var i = 0; i < DemoDrivers.Length; i++) carF2[i] = Math.Max(0, (leaderProgress - progress[i]) * LapSeconds);
        var sessionTimeRemain = TotalLaps * LapSeconds - raceSeconds;

        int flags;
        double pitFuel;
        double fuel;
        bool onPitRoad;
        lock (_pitSync)
        {
            // nova passagem pelo cronometro (loop da demo): volta tudo ao inicio
            if (_lastRaceSeconds >= 0 && raceSeconds < _lastRaceSeconds - 1.0)
            {
                _fuelBase = StartFuelLiters;
                _fuelBaseAtSec = 0;
                _stopLap = null;
                _lastReadLap = 0;
            }

            _lastRaceSeconds = raceSeconds;

            // cruzou a linha da volta com o combustivel no fim: o "piloto" da demo para (com ou sem pedido)
            if (_lastReadLap > 0 && lap != _lastReadLap && _stopLap is null &&
                FuelAt((lap - 1) * LapSeconds) <= FuelPerLap * 2.2)
            {
                _stopLap = lap;
                _stopStartSec = (lap - 1) * LapSeconds;
                _stopEndSec = _stopStartSec + PitStopSeconds;
            }

            _lastReadLap = lap;

            // concluiu a parada: abastece o pedido (limitado ao tanque), limpa o servico
            if (_stopLap is not null && raceSeconds >= _stopEndSec)
            {
                var at = _stopEndSec;
                var fuelAtStop = FuelAt(at);
                // com pedido de combustivel: abastece o pedido; sem pedido: a equipe da demo enche o tanque
                var requested = _pitFuel > 0.01 ? _pitFuel : TankLiters - fuelAtStop;
                var add = Math.Min(Math.Max(0, requested), TankLiters - fuelAtStop);
                _fuelBase = Math.Min(TankLiters, fuelAtStop + add);
                _fuelBaseAtSec = at;
                _pitFlags = 0;
                _pitFuel = 0;
                _stopLap = null;
            }

            onPitRoad = _stopLap is not null && raceSeconds >= _stopStartSec && raceSeconds < _stopEndSec;
            if (onPitRoad)
            {
                speed = Math.Min(speed, 60.0);
                gear = 2;
            }

            fuel = FuelAt(raceSeconds);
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
            Throttle = onPitRoad ? 0.25 : throttle,
            Brake = onPitRoad ? 0.0 : brake,
            FuelLiters = fuel,
            FuelPct = fuel / TankLiters,
            FuelUsePerHour = FuelPerLap / LapSeconds * 3600.0,
            FuelTankMaxLiters = TankLiters,
            TrackTempC = weather.Precip > 0 ? 26.0 : 34.0,
            AirTempC = weather.Precip > 0 ? 21.0 : 27.0,
            LatAccel = 12.0 * Math.Sin(2 * Math.PI * 5 * pct) * pace,
            LongAccel = onPitRoad ? 0.0 : (brake > 0.2 ? -8.0 : (throttle > 0.5 ? 3.0 : 0.0)),
            SteeringRad = 0.42 * Math.Sin(2 * Math.PI * 5 * pct),
            Lat = 23.7036 + 0.0075 * Math.Sin(2 * Math.PI * pct) + 0.0018 * Math.Sin(2 * Math.PI * 3 * pct),
            Lon = -46.6997 + 0.0110 * Math.Cos(2 * Math.PI * pct) + 0.0022 * Math.Sin(2 * Math.PI * 2 * pct),
            OilPress = 480.0,
            WaterTempC = 92.0,
            OilTempC = 104.0,
            TrackWetness = weather.Wetness,
            Precipitation = weather.Precip,
            Lap = lap,
            LapDistPct = pct,
            LapCurrentSec = tInLap,
            LapLastSec = lastLap,
            LapBestSec = bestLap,
            Position = carPosition[0],
            ClassPosition = carPosition[0],
            TotalCars = DemoDrivers.Length,
            SessionTimeSec = raceSeconds,
            SessionTimeRemainSec = sessionTimeRemain,
            SessionLapsRemain = TotalLaps - lap + 1,
            SessionLapsRemainEx = TotalLaps - lap + 1,
            SessionLapsTotal = TotalLaps,
            OnTrack = true,
            OnPitRoad = onPitRoad,
            InGarage = false,
            Flags = FlagNames.Green,
            PitSvcFlags = flags,
            PitSvcFuelLiters = pitFuel,
            FastRepairAvailable = 1,
            TireCompound = _tireCompound,
            EngineWarnings = 0,
            TrackLengthKm = TrackLengthKm,
            SectorStartPcts = SimSectors,
            PlayerCarIdx = 0,
            CarIdxLapDistPct = lapPct,
            CarIdxLastLapTime = carLastLap,
            CarIdxPosition = carPosition,
            CarIdxClassPosition = carPosition,
            CarIdxTrackSurface = carSurface,
            CarIdxOnPitRoad = new bool[DemoDrivers.Length],
            CarIdxF2Time = carF2,
            CarIdxDriverName = DemoDrivers.Select(d => d.Name).ToArray(),
            CarIdxCarNumber = DemoDrivers.Select(d => d.Number).ToArray(),
            CarIdxClassId = Enumerable.Repeat(1, DemoDrivers.Length).ToArray(),
            PlayerClassId = 1,
            CarLeftRight = leftRight,
            IncidentCount = 0,
            IncidentLimit = 17,
            PitRepairLeftSec = 0,
            PitOptRepairLeftSec = 0,
            TowTimeSec = 0,
        };
    }

    private double FuelAt(double raceSeconds) =>
        Math.Clamp(_fuelBase - FuelPerLap * (raceSeconds - _fuelBaseAtSec) / LapSeconds, 0, TankLiters);

    private bool HasPitRequest() => _pitFuel > 0.01 || _pitFlags != 0;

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
