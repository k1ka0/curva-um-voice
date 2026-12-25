using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Telemetry;

/// <summary>
/// Fonte de demonstracao: gera uma corrida plausivel (Interlagos, 12 voltas,
/// 2,4 L por volta) sem o iRacing aberto. SEMPRE marcada como DEMO na interface.
/// </summary>
public sealed class SimulatedTelemetrySource : ITelemetrySource
{
    private readonly Func<DateTime> _clock;
    private readonly DateTime _start;

    public const double LapSeconds = 93.0;
    public const double FuelPerLap = 2.4;
    public const double StartFuelLiters = 28.0;
    public const int TotalLaps = 12;
    public const double TrackLengthKm = 4.309;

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
            FuelPct = fuel / 46.0,
            TrackTempC = 34.0,
            AirTempC = 27.0,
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
            SessionLapsTotal = TotalLaps,
            OnTrack = true,
            OnPitRoad = false,
            InGarage = false,
            Flags = FlagNames.Green,
            PitSvcFlags = 0,
            PitSvcFuelLiters = 0,
            TrackLengthKm = TrackLengthKm,
        };
    }
}
