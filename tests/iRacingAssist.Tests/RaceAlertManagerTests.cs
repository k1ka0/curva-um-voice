using iRacingAssist.Core.Alerts;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Tests;

public class RaceAlertManagerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 25, 12, 0, 0, TimeSpan.FromHours(-3));

    private static RaceEngineerState State(TelemetrySnapshot telemetry, FuelPlan? fuel = null) =>
        new() { Telemetry = telemetry, Fuel = fuel ?? new FuelPlan() };

    private static TelemetrySnapshot Race(uint flags = FlagNames.Green, int? warnings = 0) =>
        TestData.Race() with { Flags = flags, EngineWarnings = warnings };

    [Fact]
    public void SemConexao_NaoGeraAlerta()
    {
        var manager = new RaceAlertManager();
        var state = State(new TelemetrySnapshot { Mode = SourceMode.Disconnected, Flags = FlagNames.Yellow });

        Assert.Empty(manager.Evaluate(state, T0));
    }

    [Fact]
    public void BandeiraAmarela_DisparaNaTransicaoESoUmaVez()
    {
        var manager = new RaceAlertManager();

        Assert.Empty(manager.Evaluate(State(Race(FlagNames.Green)), T0));
        var first = manager.Evaluate(State(Race(FlagNames.Yellow)), T0.AddSeconds(1));
        Assert.Single(first);
        Assert.Equal("flag.yellow", first[0].Key);
        Assert.Equal(AlertSeverity.Important, first[0].Severity);

        Assert.Empty(manager.Evaluate(State(Race(FlagNames.Yellow | FlagNames.Caution)), T0.AddSeconds(2)));
        Assert.Empty(manager.Evaluate(State(Race(FlagNames.Yellow)), T0.AddSeconds(3)));
    }

    [Fact]
    public void BandeiraAmarela_RepeteDepoisDoCooldown()
    {
        var manager = new RaceAlertManager();
        manager.Evaluate(State(Race(FlagNames.Green)), T0);
        manager.Evaluate(State(Race(FlagNames.Yellow)), T0.AddSeconds(1));
        manager.Evaluate(State(Race(FlagNames.Green)), T0.AddSeconds(2));

        Assert.Empty(manager.Evaluate(State(Race(FlagNames.Yellow)), T0.AddSeconds(5)));
        manager.Evaluate(State(Race(FlagNames.Green)), T0.AddSeconds(20));
        Assert.Single(manager.Evaluate(State(Race(FlagNames.Yellow)), T0.AddSeconds(30)));
    }

    [Fact]
    public void BandeiraAzulImportanteEPretaCritica()
    {
        var manager = new RaceAlertManager();
        manager.Evaluate(State(Race()), T0);

        var blue = manager.Evaluate(State(Race(FlagNames.Blue)), T0.AddSeconds(1));
        Assert.Equal(AlertSeverity.Important, blue.Single(a => a.Key == "flag.blue").Severity);

        var black = manager.Evaluate(State(Race(FlagNames.Black)), T0.AddSeconds(2));
        Assert.Equal(AlertSeverity.Critical, black.Single(a => a.Key == "flag.black").Severity);
    }

    [Fact]
    public void QuadriculadaEhCritica()
    {
        var manager = new RaceAlertManager();
        manager.Evaluate(State(Race()), T0);

        var alert = manager.Evaluate(State(Race(FlagNames.Checkered)), T0.AddSeconds(1));

        Assert.Contains(alert, a => a.Key == "flag.checkered" && a.Severity == AlertSeverity.Critical);
    }

    [Fact]
    public void UltimaVolta_PelaBandeiraBranca_UmaVezPorVolta()
    {
        var manager = new RaceAlertManager();
        var lap5 = TestData.Race(lap: 5) with { Flags = FlagNames.White };
        var lap6 = TestData.Race(lap: 6) with { Flags = FlagNames.White };

        Assert.Single(manager.Evaluate(State(lap5), T0), a => a.Key == "race.lastlap");
        Assert.Empty(manager.Evaluate(State(lap5), T0.AddSeconds(5)));
        Assert.Single(manager.Evaluate(State(lap6), T0.AddSeconds(60)), a => a.Key == "race.lastlap");
    }

    [Fact]
    public void UltimaVolta_PorVoltasRestantes()
    {
        var manager = new RaceAlertManager();
        var last = TestData.Race(lapsRemain: 1);

        var alerts = manager.Evaluate(State(last), T0);

        Assert.Single(alerts, a => a.Key == "race.lastlap");
    }

    [Fact]
    public void ReparoObrigatorioEPressaoDeOleo()
    {
        var manager = new RaceAlertManager();
        manager.Evaluate(State(Race()), T0);

        var repair = manager.Evaluate(State(Race(warnings: 0x80)), T0.AddSeconds(1));
        Assert.Contains(repair, a => a.Key == "engine.mandrepair" && a.Severity == AlertSeverity.Important);

        var optional = manager.Evaluate(State(Race(warnings: 0x80 | 0x100)), T0.AddSeconds(2));
        Assert.Contains(optional, a => a.Key == "engine.optrepair" && a.Severity == AlertSeverity.Info);

        var oil = manager.Evaluate(State(Race(warnings: 0x80 | 0x100 | 0x04)), T0.AddSeconds(3));
        Assert.Contains(oil, a => a.Key == "engine.oilpressure" && a.Severity == AlertSeverity.Critical);
    }

    [Fact]
    public void AvioDoMotor_NaoRepeteEnquantoContinuaAceso()
    {
        var manager = new RaceAlertManager();
        manager.Evaluate(State(Race()), T0);
        Assert.Single(manager.Evaluate(State(Race(warnings: 0x01)), T0.AddSeconds(1)));

        Assert.Empty(manager.Evaluate(State(Race(warnings: 0x01)), T0.AddSeconds(4)));
    }

    [Fact]
    public void Chuva_PistaMolhadaEAvisoDeChuva_RespeitamCooldown()
    {
        var manager = new RaceAlertManager();
        var dry = TestData.Race() with { TrackWetness = 1, Precipitation = 0.0 };
        manager.Evaluate(State(dry), T0);

        var wet = TestData.Race() with { TrackWetness = 4, Precipitation = 0.0 };
        var alerts = manager.Evaluate(State(wet), T0.AddSeconds(1));
        Assert.Contains(alerts, a => a.Key == "weather" && a.Text.Contains("molhada"));

        var raining = wet with { Precipitation = 0.6 };
        Assert.Empty(manager.Evaluate(State(raining), T0.AddSeconds(5)));   // dentro do cooldown de 90 s

        var stopped = raining with { Precipitation = 0.0 };
        var later = manager.Evaluate(State(stopped), T0.AddSeconds(120));
        Assert.Contains(later, a => a.Key == "weather" && a.Text.Contains("chuva parou"));
    }

    [Fact]
    public void PistaSeca_AvisaSeca()
    {
        var manager = new RaceAlertManager();
        manager.Evaluate(State(TestData.Race() with { TrackWetness = 4 }), T0);

        var alerts = manager.Evaluate(State(TestData.Race() with { TrackWetness = 1 }), T0.AddSeconds(5));

        Assert.Contains(alerts, a => a.Key == "weather" && a.Text.Contains("secando"));
    }

    [Fact]
    public void Combustivel_DesceOsDegraus3_2_1_0()
    {
        var manager = new RaceAlertManager();
        var plan = new FuelPlan { LapsRemaining = 20, Verdict = FuelVerdict.Enough };

        var three = manager.Evaluate(State(Race(), plan with { AutonomyLaps = 3.4 }), T0);
        Assert.Equal(AlertSeverity.Important, three.Single(a => a.Key == "fuel.autonomy.3").Severity);
        Assert.Empty(manager.Evaluate(State(Race(), plan with { AutonomyLaps = 3.1 }), T0.AddSeconds(10)));

        var two = manager.Evaluate(State(Race(), plan with { AutonomyLaps = 2.0 }), T0.AddSeconds(60));
        Assert.Contains(two, a => a.Key == "fuel.autonomy.2" && a.Severity == AlertSeverity.Important);

        var one = manager.Evaluate(State(Race(), plan with { AutonomyLaps = 1.2 }), T0.AddSeconds(120));
        Assert.Contains(one, a => a.Key == "fuel.autonomy.1" && a.Severity == AlertSeverity.Critical);

        var zero = manager.Evaluate(State(Race(), plan with { AutonomyLaps = 0.4 }), T0.AddSeconds(180));
        Assert.Contains(zero, a => a.Key == "fuel.autonomy.0" && a.Severity == AlertSeverity.Critical);
    }

    [Fact]
    public void CombustivelSuficiente_ParaOsDegraus()
    {
        var manager = new RaceAlertManager();
        var plan = new FuelPlan { LapsRemaining = 3, AutonomyLaps = 3.9, Verdict = FuelVerdict.Enough };

        Assert.Empty(manager.Evaluate(State(Race(), plan), T0));
    }

    [Fact]
    public void Reabastece_EVoltaAAlertarNoProximoDegrau()
    {
        var manager = new RaceAlertManager();
        var plan = new FuelPlan { LapsRemaining = 20, Verdict = FuelVerdict.Enough };

        manager.Evaluate(State(Race(), plan with { AutonomyLaps = 3.0 }), T0);
        Assert.Empty(manager.Evaluate(State(Race(), plan with { AutonomyLaps = 9.0 }), T0.AddSeconds(60)));   // abasteceu

        var again = manager.Evaluate(State(Race(), plan with { AutonomyLaps = 3.0 }), T0.AddSeconds(120));
        Assert.Contains(again, a => a.Key == "fuel.autonomy.3");
    }

    [Fact]
    public void FaltaCombustivel_AvisaUmaVezEAvisaSobra()
    {
        var manager = new RaceAlertManager();
        var plan = new FuelPlan
        {
            LapsRemaining = 11,
            AutonomyLaps = 2.0,
            Verdict = FuelVerdict.NotEnough,
            FuelShortfallLiters = 3.5,
        };

        var alerts = manager.Evaluate(State(Race(), plan), T0);
        Assert.Single(alerts, a => a.Key == "fuel.shortfall" && a.Text.Contains("3,5"));
        Assert.DoesNotContain(alerts, a => a.Key == "fuel.autonomy.2");   // nao fala duas coisas de combustivel juntas

        Assert.Empty(manager.Evaluate(State(Race(), plan), T0.AddSeconds(30)));
    }

    [Fact]
    public void ConsumoAcimaDaMedia_Info()
    {
        var manager = new RaceAlertManager();
        var plan = new FuelPlan
        {
            LapsRemaining = 6,
            AutonomyLaps = 9,
            Verdict = FuelVerdict.Enough,
            Samples = 3,
            MedianPerLap = 2.4,
            LastLapPerLap = 3.0,
        };

        var alerts = manager.Evaluate(State(Race(), plan), T0);

        Assert.Contains(alerts, a => a.Key == "fuel.spike" && a.Severity == AlertSeverity.Info);
    }

    [Fact]
    public void Posicao_SoFalaDepoisDeEstabilizar()
    {
        var manager = new RaceAlertManager();
        var fourth = TestData.Race() with { Position = 4, SessionKind = SessionKind.Race };
        var third = fourth with { Position = 3 };

        Assert.Empty(manager.Evaluate(State(fourth), T0));
        Assert.Empty(manager.Evaluate(State(third), T0.AddSeconds(1)));
        Assert.Empty(manager.Evaluate(State(third), T0.AddSeconds(5)));   // ainda instavel

        var alerts = manager.Evaluate(State(third), T0.AddSeconds(12));
        Assert.Single(alerts, a => a.Key == "race.position" && a.Text.Contains("ganhou uma posição") && a.Severity == AlertSeverity.Info);
    }

    [Fact]
    public void PosicaoEmTreino_NaoAnuncia()
    {
        var manager = new RaceAlertManager();
        var fourth = TestData.Race(kind: SessionKind.Practice) with { Position = 4 };
        var third = fourth with { Position = 3 };

        manager.Evaluate(State(fourth), T0);
        manager.Evaluate(State(third), T0.AddSeconds(1));
        Assert.Empty(manager.Evaluate(State(third), T0.AddSeconds(30)));
    }
}
