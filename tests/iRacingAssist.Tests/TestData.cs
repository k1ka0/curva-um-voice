using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Tests;

internal static class TestData
{
    public static TelemetrySnapshot Race(
        double? fuel = 18.5,
        int? lap = 4,
        int? lapsRemain = 9,
        int? lapsTotal = 12,
        double? timeRemain = null,
        double? bestLap = 92.5,
        int samples = 2,
        double perLap = 2.4,
        SessionKind kind = SessionKind.Race)
    {
        return new TelemetrySnapshot
        {
            Mode = SourceMode.Demo,
            TrackName = "Autódromo José Carlos Pace",
            CarName = "Ferrari 488 GT3 Evo 2020",
            SessionKind = kind,
            SessionType = "Race",
            FuelLiters = fuel,
            Lap = lap,
            SessionLapsRemain = lapsRemain,
            SessionLapsTotal = lapsTotal,
            SessionTimeRemainSec = timeRemain,
            LapBestSec = bestLap,
            Position = 4,
            ClassPosition = 4,
            TotalCars = 12,
            Flags = FlagNames.Green,
            OnTrack = true,
        };
    }

    public static (Core.Engineer.RaceEngineerService Engineer, TelemetrySnapshot Last) WithFuelSamples(
        double perLap = 2.4, int samples = 2, double finalFuel = 18.5, int startLap = 1)
    {
        var engineer = new Core.Engineer.RaceEngineerService(marginLaps: 0.5);
        var lap = startLap;
        var fuel = finalFuel + perLap * samples;
        TelemetrySnapshot last = Race();
        engineer.Process(Race(fuel: fuel, lap: lap));
        for (var i = 0; i < samples; i++)
        {
            lap++;
            fuel -= perLap;
            last = Race(fuel: fuel, lap: lap);
            engineer.Process(last);
        }

        return (engineer, last);
    }
}
