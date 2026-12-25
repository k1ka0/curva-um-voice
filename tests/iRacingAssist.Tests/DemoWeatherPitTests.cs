using iRacingAssist.Core.Alerts;
using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;
using iRacingAssist.Telemetry;

namespace iRacingAssist.Tests;

/// <summary>Demo com clima e paradas simuladas + alertas de chuva com impacto e dica de composto.</summary>
public class DemoWeatherPitTests
{
    private static readonly DateTime T0 = new(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);

    private static TelemetrySnapshot At(SimulatedTelemetrySource source, ref DateTime now, double seconds)
    {
        now = T0.AddSeconds(seconds);
        return source.Read();
    }

    [Fact]
    public void DemoPassaPorSecoChuvaESecagem()
    {
        var now = T0;
        var source = new SimulatedTelemetrySource(() => now);

        var seco = At(source, ref now, 5 * SimulatedTelemetrySource.LapSeconds);
        Assert.Equal(1, seco.TrackWetness);
        Assert.Equal(0, seco.Precipitation);
        Assert.InRange(seco.LapLastSec!.Value, 92, 94);

        var chuva = At(source, ref now, 18 * SimulatedTelemetrySource.LapSeconds);
        Assert.True(chuva.TrackWetness >= 5);
        Assert.True(chuva.Precipitation > 0.5);
        Assert.True(chuva.LapLastSec > 100);   // volta mais lenta na chuva

        var secando = At(source, ref now, 26 * SimulatedTelemetrySource.LapSeconds);
        Assert.Equal(3, secando.TrackWetness);
        Assert.True(secando.Precipitation < 0.2);

        var secoDeNovo = At(source, ref now, 32 * SimulatedTelemetrySource.LapSeconds);
        Assert.Equal(1, secoDeNovo.TrackWetness);
        Assert.Equal(0, secoDeNovo.Precipitation);
        Assert.InRange(secoDeNovo.LapLastSec!.Value, 91, 95);   // volta volta ao ritmo seco
    }

    [Fact]
    public void DemoSimulaParadaDeBoxQuandoHaPedidoECombustivelNoFim()
    {
        var now = T0;
        var source = new SimulatedTelemetrySource(() => now);
        const double L = SimulatedTelemetrySource.LapSeconds;

        // fim da volta 11: sem pedido de box -> nada acontece
        var antes = At(source, ref now, 11 * L - 4);
        Assert.Equal(11, antes.Lap);
        Assert.False(antes.OnPitRoad);

        // pede 40 L e os pneus dianteiros
        source.SendPitCommand(CarCommandKind.Fuel, 40);
        source.SendPitCommand(CarCommandKind.LeftFront, 0);
        source.SendPitCommand(CarCommandKind.RightFront, 0);

        // comeca a volta 12 com ~3,6 L: o "piloto" entra no box
        var parada = At(source, ref now, 11 * L + 3);
        Assert.Equal(12, parada.Lap);
        Assert.True(parada.OnPitRoad);
        Assert.InRange(parada.FuelLiters!.Value, 2.5, 4.5);
        Assert.True(parada.SpeedKmh < 65);
        Assert.Equal(PitServiceFlags.Fuel | PitServiceFlags.LeftFront | PitServiceFlags.RightFront, parada.PitSvcFlags);
        Assert.Equal(40, parada.PitSvcFuelLiters);

        // termina a parada: abasteceu o pedido (limitado ao tanque), limpou o servico e saiu da rua de box
        var depois = At(source, ref now, 11 * L + SimulatedTelemetrySource.PitStopSeconds + 6);
        Assert.False(depois.OnPitRoad);
        Assert.InRange(depois.FuelLiters!.Value, 41, 44);
        Assert.Equal(0, depois.PitSvcFlags);
        Assert.Equal(0, depois.PitSvcFuelLiters);
    }

    [Fact]
    public void DemoParaSozinhoQuandoOCombustivelAcabaEEncheOTanque()
    {
        var now = T0;
        var source = new SimulatedTelemetrySource(() => now);
        const double L = SimulatedTelemetrySource.LapSeconds;

        At(source, ref now, 11 * L - 4);
        var virada = At(source, ref now, 11 * L + 9);

        Assert.Equal(12, virada.Lap);
        Assert.True(virada.OnPitRoad);
        Assert.InRange(virada.FuelLiters!.Value, 2.5, 3.8);

        var depois = At(source, ref now, 11 * L + SimulatedTelemetrySource.PitStopSeconds + 5);
        Assert.False(depois.OnPitRoad);
        Assert.InRange(depois.FuelLiters!.Value, 45, 46.1);
        Assert.Equal(0, depois.PitSvcFlags);
        Assert.Equal(0, depois.PitSvcFuelLiters);
    }

    [Fact]
    public void NaRuaDeBoxNaoAlertaAutonomia()
    {
        var manager = new RaceAlertManager();
        var snap = TestData.Race(lap: 10) with
        {
            Mode = SourceMode.Demo,
            OnTrack = true,
            OnPitRoad = true,
            FuelLiters = 1.5,
            SessionKind = SessionKind.Race,
        };
        var fuel = new FuelPlan { FuelLiters = 1.5, EffectivePerLap = 2.4, AutonomyLaps = 0.6, LapsRemaining = 30, MarginLaps = 0.5 };
        var alerts = manager.Evaluate(new RaceEngineerState { Telemetry = snap, Fuel = fuel }, DateTimeOffset.Now);

        Assert.DoesNotContain(alerts, a => a.Key.StartsWith("fuel.", StringComparison.Ordinal));
    }

    [Fact]
    public void AlertaDeChuvaExplicaQuedaDeVoltaEDicaDeComposto()
    {
        var alerts = new RaceAlertManager();
        var seco = Estado(wetness: 1, lapLast: 93.1, nextStopFrom: 20, nextStopTo: 22);
        alerts.Evaluate(seco, DateTimeOffset.Now);

        var chuva = Estado(wetness: 6, lapLast: 108.2, nextStopFrom: 20, nextStopTo: 22);
        var emitted = alerts.Evaluate(chuva, DateTimeOffset.Now.AddSeconds(5));
        var rain = Assert.Single(emitted, a => a.Key == "weather");
        Assert.Equal(AlertSeverity.Important, rain.Severity);
        Assert.Contains("molhada", rain.Text);
        Assert.Contains("Sua volta caiu de 1:33 para 1:48", rain.Text);
        Assert.Contains("Com o tanque atual você faz cerca de 15 voltas", rain.Text);
        Assert.Contains("entre as voltas 20 e 22", rain.Text);
        Assert.Contains("pneu de chuva", rain.Text);

        var secando = Estado(wetness: 2, lapLast: 94.0, nextStopFrom: 20, nextStopTo: 22);
        var drying = alerts.Evaluate(secando, DateTimeOffset.Now.AddSeconds(95));
        var dry = Assert.Single(drying, a => a.Key == "weather");
        Assert.Contains("secando", dry.Text);
        Assert.Contains("Sua volta voltou para 1:34", dry.Text);
        Assert.Contains("pneu seco", dry.Text);
    }

    private static RaceEngineerState Estado(int wetness, double lapLast, int nextStopFrom, int nextStopTo)
    {
        var snap = TestData.Race(lap: 5) with
        {
            Mode = SourceMode.Demo,
            Lap = 5,
            OnTrack = true,
            FuelTankMaxLiters = 46,
            FuelLiters = 38,
            TrackWetness = wetness,
            Precipitation = wetness >= 4 ? 0.7 : 0.0,
            LapLastSec = lapLast,
            SessionKind = SessionKind.Race,
        };
        var fuel = new FuelPlan
        {
            FuelLiters = 38,
            EffectivePerLap = 2.4,
            AutonomyLaps = 15.3,
            LapsRemaining = 30,
            MarginLaps = 0.5,
            EstimatedLapSec = lapLast,
            Basis = FuelBasis.Measured,
        };
        var plan = RacePlanCalculator.Compute(fuel, snap, 30);
        return new RaceEngineerState
        {
            Telemetry = snap,
            Fuel = fuel,
            Plan = plan with { NextStopWindowFromLap = nextStopFrom, NextStopWindowToLap = nextStopTo },
        };
    }

    [Fact]
    public void DemoCompletaCorridaLongaComPlanoAutomaticoEParadas()
    {
        var now = T0;
        var source = new SimulatedTelemetrySource(() => now);
        var engineer = new RaceEngineerService(marginLaps: 0.5) { PitLossSeconds = 30 };
        var dispatcher = new PitCommandDispatcher(source, () => engineer.State, () => ChatMacroLibrary.FromIni(""), TimeSpan.FromSeconds(3));
        var auto = new PlanAutoApplier(dispatcher, () => engineer.State) { AutoApplyEnabled = true };

        var state = engineer.Process(source.Read());
        dispatcher.OnSnapshot(state.Telemetry);
        auto.OnSnapshot(state.Telemetry);

        var armed = false;
        var stops = 0;
        var wasOnPitRoad = false;
        var minFuelOnTrack = 99.0;
        double? firstPlanStops = null;

        for (var t = 2.0; t < SimulatedTelemetrySource.TotalLaps * SimulatedTelemetrySource.LapSeconds - 4; t += 2.0)
        {
            now = T0.AddSeconds(t);
            state = engineer.Process(source.Read());
            dispatcher.OnSnapshot(state.Telemetry);
            auto.OnSnapshot(state.Telemetry);

            if (!armed && state.Plan.Available && state.Telemetry.Lap >= 3)
            {
                firstPlanStops = state.Plan.StopsPlanned;
                armed = auto.TryArm(out _);
            }

            var onPitRoad = state.Telemetry.OnPitRoad;
            if (onPitRoad && !wasOnPitRoad) stops++;
            if (!onPitRoad && state.Telemetry.FuelLiters is { } f) minFuelOnTrack = Math.Min(minFuelOnTrack, f);
            wasOnPitRoad = onPitRoad;
        }

        Assert.True(armed);
        Assert.True(firstPlanStops >= 2);          // corrida de 40 voltas com tanque de 46 L: pelo menos 2 paradas
        Assert.True(stops >= 2, $"paradas simuladas: {stops}");
        Assert.True(minFuelOnTrack > 0.5, $"combustível mínimo na pista: {minFuelOnTrack:0.0}");
        Assert.True(state.Telemetry.Lap >= SimulatedTelemetrySource.TotalLaps - 2);
    }
}
