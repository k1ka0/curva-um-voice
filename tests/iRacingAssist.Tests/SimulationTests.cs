using iRacingAssist.Core.Telemetry;
using iRacingAssist.Telemetry;

namespace iRacingAssist.Tests;

public class SimulationTests
{
    [Fact]
    public void FonteSimulada_MarcadaComoDemo()
    {
        var snapshot = new SimulatedTelemetrySource().Read();

        Assert.Equal(SourceMode.Demo, snapshot.Mode);
        Assert.Equal(SessionKind.Race, snapshot.SessionKind);
        Assert.Equal("Autódromo José Carlos Pace", snapshot.TrackName);
        Assert.Equal(SimulatedTelemetrySource.TotalLaps, snapshot.SessionLapsTotal);
        Assert.InRange(snapshot.FuelLiters!.Value, 0, SimulatedTelemetrySource.StartFuelLiters);
        Assert.True(snapshot.SpeedKmh > 0);
    }

    [Fact]
    public void Simulacao_PercorreAsVoltasEConsomeCombustivel()
    {
        var now = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);
        var source = new SimulatedTelemetrySource(() => now);

        var lap1 = source.Read();
        now = now.AddSeconds(SimulatedTelemetrySource.LapSeconds);
        var lap2 = source.Read();

        Assert.Equal(1, lap1.Lap);
        Assert.Equal(2, lap2.Lap);
        Assert.Equal(SimulatedTelemetrySource.StartFuelLiters, lap1.FuelLiters!.Value, 1);
        Assert.Equal(SimulatedTelemetrySource.StartFuelLiters - SimulatedTelemetrySource.FuelPerLap, lap2.FuelLiters!.Value, 1);
        Assert.Equal(SimulatedTelemetrySource.TotalLaps - 1, lap2.SessionLapsRemain);   // corrida longa da demo, na volta 2
    }

    [Fact]
    public void Integracao_SimuladorAlimentaTrackerEEngenheiro()
    {
        var now = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);
        var source = new SimulatedTelemetrySource(() => now);
        var engineer = new Core.Engineer.RaceEngineerService(marginLaps: 0.5);

        Core.Engineer.RaceEngineerState state = engineer.Process(source.Read());
        for (var i = 0; i < 3; i++)
        {
            now = now.AddSeconds(SimulatedTelemetrySource.LapSeconds);
            state = engineer.Process(source.Read());
        }

        Assert.Equal(3, state.Fuel.Samples);
        Assert.Equal(SimulatedTelemetrySource.FuelPerLap, state.Fuel.MedianPerLap!.Value, 2);
        Assert.Equal(4, state.Telemetry.Lap);
        Assert.Equal(SimulatedTelemetrySource.TotalLaps - 3, state.Fuel.LapsRemaining!.Value);
        // 30 - 2.4*3 = 22.8 L; precisa de (37+0.5)*2.4 = 90 L
        Assert.Equal(Core.Strategy.FuelVerdict.NotEnough, state.Fuel.Verdict);
    }
}
