using iRacingAssist.Core.Alerts;
using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Coaching;
using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Config;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;
using iRacingAssist.History;

namespace iRacingAssist.Tests;

/// <summary>v2.2: porteiro de trecho calmo para respostas, coach por curva, metas, erros repetidos e "essa curva e meu jeito".</summary>
public class CoachTests
{
    // ---------- (1)(2) respostas diretas no silencio / so nas retas: avaliar o trecho ----------

    private static TelemetrySnapshot Car(double brake = 0, double latG = 0, double steer = 0.02, bool onPitRoad = false) =>
        TestData.Race(lap: 5) with
        {
            Mode = SourceMode.Demo,
            OnTrack = true,
            OnPitRoad = onPitRoad,
            Brake = brake,
            LatAccel = latG,
            SteeringRad = steer,
            Throttle = 1.0,
            SpeedKmh = 200,
        };

    [Fact]
    public void TrechoCalmoConsideraFreioCurvaEVolante()
    {
        Assert.True(SpeechMoment.IsCalm(Car()));
        Assert.False(SpeechMoment.IsCalm(Car(brake: 0.8)));
        Assert.False(SpeechMoment.IsCalm(Car(latG: 15)));
        Assert.False(SpeechMoment.IsCalm(Car(steer: 0.35)));
        Assert.True(SpeechMoment.IsCalm(Car(onPitRoad: true)));      // rua de box: pode responder
    }

    [Fact]
    public void ModoNormalFalaNaHoraNoSilencioEsperaOTrechoCalmo()
    {
        var gate = new CalmSpeechGate();
        var t = DateTimeOffset.Now;
        var braking = Car(brake: 0.9, latG: 14, steer: 0.30);

        // normal: fala na hora, mesmo freando
        Assert.True(gate.Offer("resposta", braking, SpeechMode.Normal, false, t, out var now1));
        Assert.Equal("resposta", now1);
        Assert.False(gate.HasPending);

        // silencio: guarda enquanto freia
        Assert.False(gate.Offer("resposta", braking, SpeechMode.Mute, false, t, out var now2));
        Assert.Null(now2);
        Assert.True(gate.HasPending);
        Assert.Contains("resposta", gate.PendingText);

        // ainda freando logo depois: continua esperando
        Assert.Null(gate.Ready(braking, false, t.AddSeconds(1)));

        // entrou numa reta / trecho calmo: fala
        Assert.Equal("resposta", gate.Ready(Car(), false, t.AddSeconds(2)));
        Assert.False(gate.HasPending);
    }

    [Fact]
    public void NoSilencioComCurvaLongaFalaDepoisDoTempoMaximo()
    {
        var gate = new CalmSpeechGate { MaxDefer = TimeSpan.FromSeconds(8) };
        var t = DateTimeOffset.Now;
        var corner = Car(brake: 0.6, latG: 12, steer: 0.25);

        Assert.False(gate.Offer("resposta", corner, SpeechMode.StraightsOnly, false, t, out _));
        Assert.Null(gate.Ready(corner, false, t.AddSeconds(7)));
        Assert.Equal("resposta", gate.Ready(corner, false, t.AddSeconds(8)));
    }

    [Fact]
    public void NovaPerguntaSubstituiARespostaAdiada()
    {
        var gate = new CalmSpeechGate();
        var t = DateTimeOffset.Now;
        var corner = Car(brake: 0.6, latG: 12, steer: 0.25);

        gate.Offer("primeira", corner, SpeechMode.Mute, false, t, out _);
        gate.Offer("segunda", corner, SpeechMode.Mute, false, t.AddSeconds(1), out _);
        Assert.Equal("segunda", gate.Ready(Car(), false, t.AddSeconds(2)));
    }

    // ---------- numero da curva na frase ----------

    [Theory]
    [InlineData("o que eu faço na curva 4?", 4)]
    [InlineData("como estou na curva 12?", 12)]
    [InlineData("como estou na curva doze?", 12)]
    [InlineData("dica para a curva três", 3)]
    [InlineData("para de corrigir a curva 7", 7)]
    [InlineData("volta a corrigir a curva 15", 15)]
    [InlineData("curva vinte e dois", 22)]
    [InlineData("não entendi a curva na volta 5", 0)]   // 5 é da volta, não da curva
    public void ExtraiONumeroDaCurva(string text, int expected)
    {
        var ok = CornerQuery.TryParseCorner(text, out var corner);
        if (expected == 0)
        {
            Assert.True(!ok || corner == 0);
        }
        else
        {
            Assert.True(ok);
            Assert.Equal(expected, corner);
        }
    }

    // ---------- comandos do coach ----------

    [Theory]
    [InlineData("para de corrigir a curva 4", CornerCommand.Mute, 4)]
    [InlineData("não corrige a curva 7", CornerCommand.Mute, 7)]
    [InlineData("essa curva é do meu jeito", CornerCommand.Mute, 0)]   // sem numero: o app pergunta qual
    [InlineData("ignora a curva 2", CornerCommand.Mute, 2)]
    [InlineData("volta a corrigir a curva 4", CornerCommand.Unmute, 4)]
    [InlineData("pode corrigir a curva 4", CornerCommand.Unmute, 4)]
    [InlineData("limpa as curvas ignoradas", CornerCommand.Clear, 0)]
    [InlineData("quanto combustível tenho", CornerCommand.None, 0)]
    [InlineData("coloca 30 litros no box", CornerCommand.None, 0)]
    public void ComandosDeCurva(string text, CornerCommand expected, int corner)
    {
        Assert.Equal(expected, CornerCommandParser.Parse(text, out var parsed));
        if (expected != CornerCommand.None) Assert.Equal(corner, parsed);
    }

    // ---------- coach por curva ----------

    private static CornerStat Corner(int index, double apexPct, double brakeM, double apexKmh, double exitKmh, double timeSec, double pickupM = 30) =>
        new()
        {
            Index = index,
            ApexPct = apexPct,
            HasBraking = true,
            BrakeStartMeters = brakeM,
            BrakeTimeSec = 1.0,
            MaxBrake = 0.9,
            BrakeStartSpeedKmh = 200,
            EntrySpeedKmh = 150,
            ApexSpeedKmh = apexKmh,
            ExitSpeedKmh = exitKmh,
            ThrottlePickupMeters = pickupM,
            TimeSec = timeSec,
        };

    private static LapRecord Lap(int number, double timeSec, bool valid, params CornerStat[] corners) =>
        new()
        {
            LapNumber = number,
            LapTimeSec = timeSec,
            Valid = valid,
            Corners = corners,
            SectorTimesSec = new[] { timeSec / 3, timeSec / 3, timeSec / 3 },
        };

    // melhor volta: C1 (0.20) freia em 100 m, ápice 120, saída 150; C2 (0.60) freia em 80 m, ápice 100, saída 130
    private static LapRecord BestLap() => Lap(3, 90.0, true,
        Corner(1, 0.20, 100, 120, 150, 3.00), Corner(2, 0.60, 80, 100, 130, 3.50));

    // volta ruim: C1 freia 16 m antes (-16), 4 km/h mais lento no ápice e 0,18 s perdidos; C2 igual
    private static LapRecord BadLap(int number = 4) => Lap(number, 90.18, true,
        Corner(1, 0.20, 84, 116, 150, 3.18), Corner(2, 0.60, 80, 100, 130, 3.50));

    [Fact]
    public void CoachDizOQueFazerNaCurva()
    {
        var laps = new[] { BestLap(), BadLap() };

        var tip = CornerCoach.TipFor(laps, 1);

        Assert.True(tip.HasTip);
        Assert.Equal("brake", tip.Kind);
        Assert.Equal(1, tip.CornerIndex);
        Assert.Contains("Na curva 1 você perde 0,18 s em relação à sua melhor volta", tip.Text);
        Assert.Contains("freou 16 m mais cedo", tip.Text);
        Assert.Contains("ápice 4 km/h mais lento", tip.Text);
        Assert.Contains("Tente frear cerca de 10 metros mais tarde", tip.Text);
        Assert.Contains("C1: +0,18 s", tip.Short);

        // curva que esta igual: "esta bem"
        var ok = CornerCoach.TipFor(laps, 2);
        Assert.True(ok.HasTip);
        Assert.Equal("ok", ok.Kind);
        Assert.Contains("Curva 2: está bem", ok.Text);
    }

    [Fact]
    public void CoachSemDadosExplicaOMotivo()
    {
        var soUma = CornerCoach.TipFor(new[] { BestLap() }, 1);
        Assert.False(soUma.HasTip);
        Assert.Contains("Preciso de mais uma volta", soUma.Text);

        var inexistente = CornerCoach.TipFor(new[] { BestLap(), BadLap() }, 9);
        Assert.False(inexistente.HasTip);
        Assert.Contains("Não encontrei a curva 9", inexistente.Text);

        var semVoltas = CornerCoach.TipFor(Array.Empty<LapRecord>(), 1);
        Assert.False(semVoltas.HasTip);
        Assert.Contains("Ainda não tenho voltas válidas", semVoltas.Text);
    }

    [Fact]
    public void CoachApontaAMaiorPerdaIgnorandoCurvaSilenciada()
    {
        var laps = new[] { BestLap(), BadLap() };
        var worst = CornerCoach.BiggestGain(laps);
        Assert.NotNull(worst);
        Assert.Equal(1, worst!.CornerIndex);

        var muted = new HashSet<int> { 1 };
        Assert.Null(CornerCoach.BiggestGain(laps, muted));
    }

    // ---------- metas ----------

    [Fact]
    public void MetaEUmaVoltaIdealPorSetoresNuncaAcimaDoMelhor()
    {
        var laps = new[]
        {
            Lap(2, 90.30, true, Corner(1, 0.20, 100, 120, 150, 3.00)).withSectors(30.10, 30.10, 30.10),
            Lap(3, 90.00, true, Corner(1, 0.20, 100, 120, 150, 3.00)).withSectors(29.90, 30.05, 30.05),
            Lap(4, 90.48, true, Corner(1, 0.20, 92, 118, 150, 3.18)).withSectors(30.20, 30.14, 30.14),
        };

        var status = GoalTracker.Build(laps);

        Assert.True(status.HasGoal);
        Assert.Equal(90.00, status.BestLapSec);
        Assert.Equal(3, status.BestLapNumber);
        Assert.InRange(status.GoalLapSec!.Value, 89.99, 90.01);   // ideal por setores >= melhor volta aqui (soma de melhores)
        Assert.True(status.GapSec >= 0);
        Assert.Contains("meta", status.Text);
        Assert.Contains("curva 1 (0,18 s)", status.Text);          // última volta perdeu 0,18 s na curva 1

        var semIdeal = GoalTracker.Build(new[] { Lap(1, 91.5, true) with { SectorTimesSec = Array.Empty<double>() } });
        Assert.True(semIdeal.HasGoal);
        Assert.Equal(91.5, semIdeal.GoalLapSec);
        Assert.Contains("Ainda não tenho setores", semIdeal.Text);

        var vazio = GoalTracker.Build(Array.Empty<LapRecord>());
        Assert.False(vazio.HasGoal);
    }

    // ---------- erros repetidos no treino ----------

    private static RaceEngineerState PracticeState(params LapRecord[] laps) => new()
    {
        Telemetry = TestData.Race(lap: 5, kind: SessionKind.Practice) with
        {
            Mode = SourceMode.Demo,
            SessionType = "Practice",
            TrackName = "Interlagos",
        },
        Laps = laps,
        Fuel = new FuelPlan(),
    };

    [Fact]
    public void CoachDoTreinoAvisaErroRepetidoNasDuasUltimasVoltas()
    {
        var coach = new PracticeCoach();
        var t = DateTimeOffset.Now;
        var state = PracticeState(BestLap(), BadLap(4), BadLap(5));

        var alerts = coach.Evaluate(state, t);

        var alert = Assert.Single(alerts);
        Assert.Equal(AlertSeverity.Important, alert.Severity);
        Assert.Equal("coach.repeat.brake.1", alert.Key);
        Assert.Contains("errando a freada da curva 1", alert.Text);
        Assert.Contains("16 metros antes", alert.Text);
        Assert.Contains("0,18 s", alert.Text);

        // avisa uma vez só por curva/tipo/sessão
        Assert.Empty(coach.Evaluate(state, t.AddSeconds(10)));
    }

    [Fact]
    public void CoachDoTreinoNaoFalaEmCorridaNemEmCurvaSilenciada()
    {
        var coach = new PracticeCoach();
        var t = DateTimeOffset.Now;

        var race = PracticeState(BestLap(), BadLap(4), BadLap(5));
        race = race with { Telemetry = race.Telemetry with { SessionKind = SessionKind.Race, SessionType = "Race" } };
        Assert.Empty(coach.Evaluate(race, t));

        var practice = PracticeState(BestLap(), BadLap(4), BadLap(5));
        Assert.Empty(coach.Evaluate(practice, t, new HashSet<int> { 1 }));
    }

    [Fact]
    public void CoachDoTreinoPrecisaDeDuasVoltasComCurvas()
    {
        var coach = new PracticeCoach();
        var t = DateTimeOffset.Now;
        Assert.Empty(coach.Evaluate(PracticeState(BestLap(), BadLap(4)), t));
    }

    // ---------- "essa curva e meu jeito" guardado por pista ----------

    [Fact]
    public void PreferenciasDeCurvaFicamGuardadasPorPista()
    {
        using var store = new LapHistoryStore(":memory:");
        ICoachPreferences prefs = new CoachPreferencesStore(store);

        prefs.SetMuted("Interlagos", 4, true);
        prefs.SetMuted("Interlagos", 7, true);
        Assert.Equal(new HashSet<int> { 4, 7 }, prefs.MutedCorners("Interlagos").ToHashSet());
        Assert.Empty(prefs.MutedCorners("Outra Pista"));

        prefs.SetMuted("Interlagos", 4, false);
        Assert.Equal(new HashSet<int> { 7 }, prefs.MutedCorners("Interlagos").ToHashSet());
    }

    [Fact]
    public void PreferenciasEmMemoriaFuncionamSemHistorico()
    {
        var prefs = new InMemoryCoachPreferences();
        prefs.SetMuted("Interlagos", 3, true);
        Assert.Contains(3, prefs.MutedCorners("Interlagos"));
        prefs.SetMuted("Interlagos", 3, false);
        Assert.Empty(prefs.MutedCorners("Interlagos"));
    }

    // ---------- parser, router e catalogo ----------

    [Theory]
    [InlineData("o que eu faço na curva 4?", EngineerIntent.AskCorner)]
    [InlineData("como estou na curva 12?", EngineerIntent.AskCorner)]
    [InlineData("como estou indo na curva 5?", EngineerIntent.AskCorner)]
    [InlineData("dica para a curva 3", EngineerIntent.AskCorner)]
    [InlineData("qual a minha meta?", EngineerIntent.AskGoal)]
    [InlineData("quanto falta para a meta?", EngineerIntent.AskGoal)]
    [InlineData("minha meta", EngineerIntent.AskGoal)]
    public void PerguntasDeCoachEntramNoInterpretador(string text, EngineerIntent expected)
    {
        Assert.Equal(expected, IntentParser.Parse(text));
    }

    [Fact]
    public void RouterRespondeACurvaComONumeroDaFrase()
    {
        var engineer = new RaceEngineerService();
        var router = new CommandRouter(engineer);

        var semNumero = router.Route("o que eu faço na curva?");
        Assert.Equal(EngineerIntent.AskCorner, semNumero.Intent);
        Assert.Contains("Não entendi qual curva", semNumero.Answer);

        var comNumero = router.Route("o que eu faço na curva 4?");
        Assert.Equal(EngineerIntent.AskCorner, comNumero.Intent);
        Assert.Contains("voltas válidas", comNumero.Answer);   // sem voltas na sessão ainda

        var meta = router.Route("qual a minha meta?");
        Assert.Equal(EngineerIntent.AskGoal, meta.Intent);
        Assert.Contains("Ainda não tenho voltas válidas", meta.Answer);
    }

    [Fact]
    public void CatalogoTemAsPerguntasEComandosDeCoach()
    {
        var data = CommandCatalog.Build();
        Assert.Equal(25, data.Questions.Count);
        Assert.Equal(2, data.CoachCommands.Count);
        Assert.Equal(63, data.Questions.Count + data.BoxCommands.Count + data.SdkCommands.Count + data.AppCommands.Count + data.VoiceCommands.Count + data.CoachCommands.Count + data.ChatCommands.Count);
        Assert.Equal(EngineerIntent.AskCorner, IntentParser.Parse(data.Questions.First(q => q.Intent == EngineerIntent.AskCorner).Phrase));
        Assert.Equal(EngineerIntent.AskGoal, IntentParser.Parse(data.Questions.First(q => q.Intent == EngineerIntent.AskGoal).Phrase));
        Assert.Contains(data.CoachCommands, c => CornerCommandParser.Parse(c.Phrase, out _) == CornerCommand.Mute);
        Assert.Contains(data.CoachCommands, c => CornerCommandParser.Parse(c.Phrase, out _) == CornerCommand.Unmute);
    }

    [Fact]
    public void ConfiguracaoPadraoDoCoachLigada()
    {
        Assert.True(new AppConfig().CoachAutoEnabled);
    }
}

internal static class LapRecordTestExtensions
{
    public static LapRecord withSectors(this LapRecord lap, params double[] sectors) => lap with { SectorTimesSec = sectors };
}
