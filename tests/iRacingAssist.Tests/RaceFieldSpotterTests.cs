using iRacingAssist.Core.Alerts;
using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Race;
using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;
using iRacingAssist.Telemetry;

namespace iRacingAssist.Tests;

/// <summary>Relativos (frente/tras/lider), spotter (lado e perigo a frente), incidentes e reparo.</summary>
public class RaceFieldSpotterTests
{
    // pista de 4 km; 4 carros: 0 = piloto, 1 a frente (mesma classe), 2 atras (mesma classe), 3 de outra classe
    private static TelemetrySnapshot FieldSnap(
        double playerPct = 0.50,
        double aheadPct = 0.53,
        double behindPct = 0.45,
        double[]? f2 = null,
        int carLeftRight = 1,
        int incidentCount = 0,
        int? incidentLimit = 17,
        double? repairMandatory = 0,
        double? repairOpt = 0,
        double? tow = 0,
        bool onTrack = true,
        bool onPitRoad = false,
        double speedKmh = 180)
    {
        return TestData.Race(lap: 5) with
        {
            Mode = SourceMode.Demo,
            TrackName = "Autódromo José Carlos Pace",
            TrackLengthKm = 4.0,
            SessionKind = SessionKind.Race,
            FuelTankMaxLiters = 46,
            FuelLiters = 30,
            FuelUsePerHour = 96,
            SpeedKmh = speedKmh,
            Lap = 5,
            LapDistPct = playerPct,
            OnTrack = onTrack,
            OnPitRoad = onPitRoad,
            Position = 2,
            ClassPosition = 2,
            TotalCars = 4,
            PlayerCarIdx = 0,
            CarIdxLapDistPct = new[] { playerPct, aheadPct, behindPct, 0.70 },
            CarIdxLastLapTime = new[] { 93.0, 92.4, 93.3, 95.0 },
            CarIdxPosition = new[] { 2, 1, 3, 4 },
            CarIdxClassPosition = new[] { 2, 1, 3, 1 },
            CarIdxTrackSurface = new[] { 3, 3, 3, 3 },
            CarIdxOnPitRoad = new bool[4],
            CarIdxF2Time = f2,
            CarIdxDriverName = new[] { "Você", "João Silva", "Marcos Lima", "Outro" },
            CarIdxCarNumber = new[] { "01", "12", "7", "99" },
            CarIdxClassId = new[] { 1, 1, 1, 2 },
            PlayerClassId = 1,
            CarLeftRight = carLeftRight,
            IncidentCount = incidentCount,
            IncidentLimit = incidentLimit,
            PitRepairLeftSec = repairMandatory,
            PitOptRepairLeftSec = repairOpt,
            TowTimeSec = tow,
        };
    }

    private static RaceEngineerState State(TelemetrySnapshot s) => new()
    {
        Telemetry = s,
        Field = RaceFieldBuilder.Build(s),
        Fuel = new FuelPlan { FuelLiters = s.FuelLiters, EffectivePerLap = 2.4, LapsRemaining = 30, MarginLaps = 0.5, AutonomyLaps = 12 },
    };

    [Fact]
    public void Relativos_DistanciaEGapDeFrenteEAtras()
    {
        var s = FieldSnap(f2: new[] { 3.0, 2.4, 4.5, 9.0 });
        var field = RaceFieldBuilder.Build(s);

        Assert.True(field.Available);
        Assert.NotNull(field.CarAhead);
        Assert.Equal("João Silva", field.CarAhead!.Car.Name);
        Assert.InRange(field.CarAhead.DistanceMeters, 119, 121);           // 0.03 de 4 km
        Assert.InRange(field.CarAhead.GapSeconds!.Value, 0.55, 0.65);      // |2.4 - 3.0|
        Assert.NotNull(field.CarBehind);
        Assert.Equal("Marcos Lima", field.CarBehind!.Car.Name);
        Assert.InRange(field.CarBehind.DistanceMeters, 199, 201);
        Assert.InRange(field.CarBehind.GapSeconds!.Value, 1.45, 1.55);
        Assert.Equal("João Silva", field.Leader!.Name);
        Assert.Equal(1, field.Leader.Position);
        Assert.InRange(field.GapToClassLeaderSeconds!.Value, 0.55, 0.65);
        Assert.NotNull(field.GapToLeaderSeconds);
    }

    [Fact]
    public void Relativos_SemF2TimeEstimaGapPelaVelocidade()
    {
        var field = RaceFieldBuilder.Build(FieldSnap(f2: null));

        // 120 m a 180 km/h = 50 m/s -> 2,4 s
        Assert.InRange(field.CarAhead!.GapSeconds!.Value, 2.2, 2.6);
    }

    [Fact]
    public void Relativos_IgnoraCarroNoBoxENaPistaSemDadosFicaIndisponivel()
    {
        var s = FieldSnap() with { CarIdxOnPitRoad = new[] { false, true, false, false } };
        var field = RaceFieldBuilder.Build(s);
        Assert.Equal("Marcos Lima", field.CarAhead!.Car.Name);

        var semDados = RaceFieldBuilder.Build(TestData.Race() with { CarIdxLapDistPct = null });
        Assert.False(semDados.Available);
    }

    [Theory]
    [InlineData(1, "limpo")]
    [InlineData(2, "esquerda")]
    [InlineData(3, "direita")]
    [InlineData(4, "dois lados")]
    [InlineData(5, "dois carros à sua esquerda")]
    [InlineData(6, "dois carros à sua direita")]
    public void RespostasDeLado(int carLeftRight, string expected)
    {
        var state = State(FieldSnap(carLeftRight: carLeftRight));
        Assert.Contains(expected, EngineerSpeech.Answer(EngineerIntent.GetSide, state));
    }

    [Fact]
    public void RespostasDeRelativosEClasse()
    {
        var state = State(FieldSnap(f2: new[] { 3.0, 2.4, 4.5, 9.0 }));

        var ahead = EngineerSpeech.Answer(EngineerIntent.GetCarAhead, state);
        Assert.Contains("João Silva, carro 12", ahead);
        Assert.Contains("120 metros à frente", ahead);
        Assert.Contains("0,6 segundos", ahead);

        var behind = EngineerSpeech.Answer(EngineerIntent.GetCarBehind, state);
        Assert.Contains("Marcos Lima, carro 7", behind);
        Assert.Contains("200 metros atrás", behind);

        var leader = EngineerSpeech.Answer(EngineerIntent.GetLeader, state);
        Assert.Contains("O líder é João Silva, carro 12", leader);
        Assert.Contains("1 segundo atrás de você", leader);
        Assert.DoesNotContain("Líder da sua classe", leader);   // o lider ja e da mesma classe

        var semDados = new RaceEngineerState { Telemetry = TestData.Race() };
        Assert.Contains("Ainda não tenho os dados dos outros carros", EngineerSpeech.Answer(EngineerIntent.GetCarAhead, semDados));
        Assert.Contains("Ainda não tenho os dados dos outros carros", EngineerSpeech.Answer(EngineerIntent.GetLeader, semDados));
    }

    [Fact]
    public void RespostasDeIncidentesEReparo()
    {
        var state = State(FieldSnap(incidentCount: 8));
        Assert.Contains("8 de 17 incidentes", EngineerSpeech.Answer(EngineerIntent.GetIncidents, state));
        Assert.Contains("faltam 9", EngineerSpeech.Answer(EngineerIntent.GetIncidents, state));

        var noLimite = State(FieldSnap(incidentCount: 17));
        Assert.Contains("limite atingido", EngineerSpeech.Answer(EngineerIntent.GetIncidents, noLimite));

        var semLimite = State(FieldSnap(incidentCount: 3, incidentLimit: null));
        Assert.Contains("3 incidentes nesta sessão", EngineerSpeech.Answer(EngineerIntent.GetIncidents, semLimite));

        var dano = State(FieldSnap(repairMandatory: 24.2, repairOpt: 9.1));
        var repair = EngineerSpeech.Answer(EngineerIntent.GetRepair, dano);
        Assert.Contains("reparo obrigatório de 25 segundos", repair);
        Assert.Contains("reparo opcional de 10 segundos", repair);

        var towed = State(FieldSnap(repairMandatory: 0, repairOpt: 0, tow: 12.4));
        Assert.Contains("guincho em 13 segundos", EngineerSpeech.Answer(EngineerIntent.GetRepair, towed));

        Assert.Contains("Sem danos", EngineerSpeech.Answer(EngineerIntent.GetRepair, State(FieldSnap())));
    }

    [Theory]
    [InlineData("tem carro do meu lado?", EngineerIntent.GetSide)]
    [InlineData("tem alguém ao lado?", EngineerIntent.GetSide)]
    [InlineData("posso mudar de faixa?", EngineerIntent.GetSide)]
    [InlineData("quem está na minha frente?", EngineerIntent.GetCarAhead)]
    [InlineData("qual a distância para o carro da frente?", EngineerIntent.GetCarAhead)]
    [InlineData("quem está atrás de mim?", EngineerIntent.GetCarBehind)]
    [InlineData("tem alguém atrás?", EngineerIntent.GetCarBehind)]
    [InlineData("quanto estou do líder?", EngineerIntent.GetLeader)]
    [InlineData("quem é o líder da minha classe?", EngineerIntent.GetLeader)]
    [InlineData("quantos incidentes eu tenho?", EngineerIntent.GetIncidents)]
    [InlineData("quanto falta para o limite de incidentes?", EngineerIntent.GetIncidents)]
    [InlineData("quanto tempo de reparo?", EngineerIntent.GetRepair)]
    [InlineData("preciso de reparo?", EngineerIntent.GetRepair)]
    [InlineData("tem guincho?", EngineerIntent.GetRepair)]
    public void PerguntasNovasEntramNoInterpretador(string text, EngineerIntent expected)
    {
        Assert.Equal(expected, IntentParser.Parse(text));
    }

    private static TelemetrySnapshot FarSnap(int carLeftRight) => FieldSnap(aheadPct: 0.62, behindPct: 0.38, carLeftRight: carLeftRight)
        with { CarIdxLapDistPct = new[] { 0.50, 0.62, 0.38, 0.70 } };

    [Fact]
    public void Spotter_AvisaLadoECooldown()
    {
        var spotter = new Spotter();
        var t0 = DateTimeOffset.Now;

        Assert.Empty(spotter.Evaluate(State(FarSnap(1)), t0));
        var left = spotter.Evaluate(State(FarSnap(2)), t0.AddSeconds(1));
        var alert = Assert.Single(left);
        Assert.Equal("Carro à esquerda.", alert.Text);
        Assert.Equal(AlertSeverity.Critical, alert.Severity);

        // mudou de lado dentro do cooldown (2,5 s): nao repete
        Assert.Empty(spotter.Evaluate(State(FarSnap(3)), t0.AddSeconds(2)));

        // depois do cooldown: avisa e logo em seguida "tudo limpo"
        var right = spotter.Evaluate(State(FarSnap(3)), t0.AddSeconds(4));
        Assert.Contains(right, a => a.Text == "Carro à direita.");
        var clear = spotter.Evaluate(State(FarSnap(1)), t0.AddSeconds(7));
        Assert.Contains(clear, a => a.Text == "Tudo limpo." && a.Severity == AlertSeverity.Info);
    }

    [Fact]
    public void Spotter_AvisaCarroParadoLentoEForaDaPistaAFrente()
    {
        var spotter = new Spotter();
        var t0 = DateTimeOffset.Now;
        spotter.HazardRangeMeters = 350;

        // carro 1 parado: primeira leitura so guarda a referencia; segunda (0,5 s depois) ja tem velocidade ~0
        var stopped = FieldSnap(aheadPct: 0.52) with { CarIdxLapDistPct = new[] { 0.50, 0.52, 0.45, 0.70 } };
        spotter.Evaluate(State(stopped), t0);
        var alerts = spotter.Evaluate(State(stopped with { CarIdxLapDistPct = new[] { 0.50, 0.52, 0.45, 0.70 } }), t0.AddSeconds(0.5));
        var hazard = Assert.Single(alerts);
        Assert.Contains("Carro parado à frente", hazard.Text);
        Assert.Contains("80 metros", hazard.Text);
        Assert.Equal(AlertSeverity.Critical, hazard.Severity);

        // cooldown: mesmo carro nao repete em 12 s
        Assert.Empty(spotter.Evaluate(State(stopped), t0.AddSeconds(1)));

        // carro fora da pista à frente (carro 4 a 100 m)
        var off = FieldSnap() with
        {
            CarIdxLapDistPct = new[] { 0.50, 0.47, 0.45, 0.525 },
            CarIdxTrackSurface = new[] { 3, 3, 3, 0 },
        };
        var offAlerts = spotter.Evaluate(State(off), t0.AddSeconds(30));
        Assert.Contains(offAlerts, a => a.Text.Contains("fora da pista") && a.Text.Contains("100 metros"));
    }

    [Fact]
    public void Spotter_CalmoComCarroRapidoNaMesmaVelocidadeENoBox()
    {
        var spotter = new Spotter();
        var t0 = DateTimeOffset.Now;

        // carro 1 a frente andando junto: 0,001 de volta a cada 0,5 s = ~29 km/h? nao: 0.001*4000m/0.5s = 8 m/s = 29 km/h -> lento!
        // andando na mesma velocidade do piloto (180 km/h = 50 m/s = 0.0125 de volta em 0,5 s): nao alerta
        var s1 = FieldSnap(aheadPct: 0.55);
        var s2 = FieldSnap(aheadPct: 0.5625);
        spotter.Evaluate(State(s1), t0);
        var none = spotter.Evaluate(State(s2), t0.AddSeconds(0.5));
        Assert.DoesNotContain(none, a => a.Key.StartsWith("spotter.hazard", StringComparison.Ordinal));

        // na rua de box: spotter fica quieto
        var pit = FieldSnap(aheadPct: 0.52, carLeftRight: 2, onPitRoad: true);
        spotter.Evaluate(State(FieldSnap(aheadPct: 0.52)), t0.AddSeconds(40));
        var quiet = spotter.Evaluate(State(pit), t0.AddSeconds(40.5));
        Assert.Empty(quiet);
    }

    [Fact]
    public void AlertasDeIncidentesEMetadeDoLimite()
    {
        var alerts = new RaceAlertManager();
        var t = DateTimeOffset.Now;

        Assert.DoesNotContain(alerts.Evaluate(State(FarSnap(1) with { IncidentCount = 0 }), t), a => a.Key.StartsWith("incident", StringComparison.Ordinal));
        var half = alerts.Evaluate(State(FarSnap(1) with { IncidentCount = 9 }), t.AddSeconds(5));
        Assert.Contains(half, a => a.Key == "incident.half" && a.Text.Contains("metade") && a.Text.Contains("9 de 17") && a.Severity == AlertSeverity.Important);

        var near = alerts.Evaluate(State(FarSnap(1) with { IncidentCount = 15 }), t.AddSeconds(10));
        var warn = Assert.Single(near, a => a.Key == "incident.limit");
        Assert.Contains("15 de 17", warn.Text);
        Assert.Contains("Mais dois", warn.Text);
        Assert.Equal(AlertSeverity.Critical, warn.Severity);

        var hit = alerts.Evaluate(State(FarSnap(1) with { IncidentCount = 17 }), t.AddSeconds(40));
        Assert.Contains(hit, a => a.Key == "incident.limit" && a.Text.Contains("limite de incidentes"));

        // sem aumento nao repete
        Assert.DoesNotContain(alerts.Evaluate(State(FarSnap(1) with { IncidentCount = 17 }), t.AddSeconds(45)), a => a.Key.StartsWith("incident", StringComparison.Ordinal));
    }

    [Fact]
    public void AlertasDeReparoETow()
    {
        var alerts = new RaceAlertManager();
        var t = DateTimeOffset.Now;

        var first = alerts.Evaluate(State(FarSnap(1) with { PitRepairLeftSec = 24, PitOptRepairLeftSec = 9 }), t);
        var repair = Assert.Single(first, a => a.Key == "repair");
        Assert.Contains("reparo obrigatório de 24 segundos", repair.Text);
        Assert.Contains("reparo opcional de 9 segundos", repair.Text);

        // mesmo dano: nao repete
        Assert.DoesNotContain(alerts.Evaluate(State(FarSnap(1) with { PitRepairLeftSec = 24, PitOptRepairLeftSec = 9 }), t.AddSeconds(5)), a => a.Key == "repair");

        // novo toque (dano aumentou): avisa de novo
        var grew = alerts.Evaluate(State(FarSnap(1) with { PitRepairLeftSec = 40, PitOptRepairLeftSec = 9 }), t.AddSeconds(30));
        Assert.Contains(grew, a => a.Key == "repair" && a.Text.Contains("reparo obrigatório de 40 segundos"));

        var tow = alerts.Evaluate(State(FarSnap(1) with { PitRepairLeftSec = 0, PitOptRepairLeftSec = 0, TowTimeSec = 12 }), t.AddSeconds(60));
        Assert.Contains(tow, a => a.Key == "tow" && a.Text.Contains("Guincho a caminho: 12 segundos"));
    }

    [Fact]
    public void SpotterPodeSerDesligadoNaConfiguracao()
    {
        var alerts = new RaceAlertManager { SpotterEnabled = false };
        var t = DateTimeOffset.Now;
        alerts.Evaluate(State(FarSnap(1)), t);

        Assert.DoesNotContain(alerts.Evaluate(State(FarSnap(2)), t.AddSeconds(1)), a => a.Key.StartsWith("spotter", StringComparison.Ordinal));
        Assert.True(new iRacingAssist.Core.Config.AppConfig().SpotterEnabled);
    }

    [Fact]
    public void DemoGeraOutrosCarrosRelativosELado()
    {
        var t0 = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);
        var now = t0;
        var source = new SimulatedTelemetrySource(() => now);

        var inicio = source.Read();
        Assert.Equal(SimulatedTelemetrySource.DemoCarCount, inicio.TotalCars);
        Assert.NotNull(inicio.CarIdxLapDistPct);
        Assert.Equal(SimulatedTelemetrySource.DemoCarCount, inicio.CarIdxLapDistPct!.Length);
        Assert.Equal("Você", inicio.CarIdxDriverName![0]);
        Assert.Equal("João Silva", inicio.CarIdxDriverName[1]);
        Assert.InRange(inicio.Position!.Value, 1, SimulatedTelemetrySource.DemoCarCount);
        Assert.Equal(inicio.Position, inicio.ClassPosition);

        var field0 = RaceFieldBuilder.Build(inicio);
        Assert.True(field0.Available);
        Assert.NotNull(field0.CarAhead);
        Assert.NotNull(field0.Leader);

        // no comeco, Marcos Lima (offset -0.002) esta ao lado direito -> CarLeftRight = 3
        Assert.Equal(3, inicio.CarLeftRight);

        // na volta 1, João Silva (mais rapido) alcanca o piloto pela esquerda
        var viuLado = false;
        for (var sec = 0.0; sec < SimulatedTelemetrySource.LapSeconds * 1.2; sec += 0.5)
        {
            now = t0.AddSeconds(sec);
            var s = source.Read();
            if (s.Lap == 1 && s.CarLeftRight == 2) viuLado = true;
        }

        Assert.True(viuLado, "João Silva deveria aparecer à esquerda na volta 1");

        // na volta 2 a Ana Souza (lenta, a frente) sai da pista
        now = t0.AddSeconds(1.5 * SimulatedTelemetrySource.LapSeconds);
        var lap2 = source.Read();
        Assert.Equal(2, lap2.Lap);
        Assert.Equal(0, lap2.CarIdxTrackSurface![4]);
        Assert.Equal(0, lap2.IncidentCount);
        Assert.Equal(17, lap2.IncidentLimit);
    }
}
