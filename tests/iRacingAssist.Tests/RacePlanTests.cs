using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Tests;

public class RacePlanTests
{
    private static TelemetrySnapshot Snap(double? tank = 46, int lap = 30, SourceMode mode = SourceMode.IRacing) =>
        TestData.Race(lap: lap) with
        {
            Mode = mode,
            Lap = lap,
            OnTrack = true,
            OnPitRoad = false,
            FuelTankMaxLiters = tank,
            FuelLiters = 30,
            SessionKind = SessionKind.Race,
        };

    private static FuelPlan Fuel(double? fuel = 30, double? perLap = 2.4, int? lapsRemain = 42, double margin = 0.5, double lapSec = 90) =>
        new()
        {
            FuelLiters = fuel,
            EffectivePerLap = perLap,
            LapsRemaining = lapsRemain,
            MarginLaps = margin,
            EstimatedLapSec = lapSec,
            Basis = FuelBasis.Measured,
        };

    [Fact]
    public void CorridaLongaGeraDuasParadasComJanelaELitros()
    {
        var plan = RacePlanCalculator.Compute(Fuel(), Snap(), 30);

        Assert.True(plan.Available);
        Assert.Equal(42, plan.LapsRemaining);
        Assert.Equal(2, plan.StopsPlanned);
        Assert.Equal(3, plan.Stints.Count);
        Assert.Equal(12, plan.Stints[0].Laps);
        Assert.Equal(44, plan.Stints[0].FuelToAddLiters);
        Assert.Equal(18, plan.Stints[1].Laps);
        Assert.Equal(28, plan.Stints[1].FuelToAddLiters);
        Assert.Equal(12, plan.Stints[2].Laps);
        Assert.True(plan.Stints[2].IsFinal);
        Assert.Equal(12, plan.NextStopInLaps);
        Assert.Equal(44, plan.NextFuelLiters);
        Assert.Equal(40, plan.NextStopWindowFromLap);
        Assert.Equal(42, plan.NextStopWindowToLap);
        Assert.Null(plan.SaveAlternative);
    }

    [Fact]
    public void ParadaCurtaPertoDoFimTemAlternativaDeEconomia()
    {
        // 25 L para 10 voltas: falta pouco (0,2 L) -> melhor economizar do que parar
        var plan = RacePlanCalculator.Compute(Fuel(fuel: 25, lapsRemain: 10), Snap(), 30);

        Assert.True(plan.Available);
        Assert.NotNull(plan.SaveAlternative);
        var save = plan.SaveAlternative!;
        Assert.Equal(1, save.LapsToSave);
        Assert.False(save.SkipsLastStopOnly);
        Assert.InRange(save.TotalLiters, 0.15, 0.25);
        Assert.InRange(save.PerLapLiters, 0.15, 0.25);
        Assert.InRange(save.PercentOfLap, 6, 10);
        Assert.Contains("Alternativa: não parar e economizar 0,2 litros por volta (8%) na última volta.", plan.Summary);
        Assert.Contains("ou economize 0,2 L/volta", plan.ShortLine);
    }

    [Fact]
    public void TextoFaladoExplicaParadasJanelasELitros()
    {
        var plan = RacePlanCalculator.Compute(Fuel(), Snap(), 30);

        Assert.Contains("Plano para as 42 voltas restantes", plan.Summary);
        Assert.Contains("2 paradas por combustível", plan.Summary);
        Assert.Contains("A primeira entre as voltas 40 e 42: coloque 44 litros", plan.Summary);
        Assert.Contains("A segunda entre as voltas 58 e 60: coloque 28 litros (só o necessário para terminar)", plan.Summary);
        Assert.Contains("margem de 0,5 volta", plan.Summary);
        Assert.Contains("Cada parada custa uns 30 segundos", plan.Summary);
        Assert.Contains("Plano: 2 paradas", plan.ShortLine);
        Assert.Contains("40–42", plan.ShortLine);
        Assert.Contains("+44 L", plan.ShortLine);
    }

    [Fact]
    public void CombustivelSuficienteNaoPrecisaDeParada()
    {
        var plan = RacePlanCalculator.Compute(Fuel(fuel: 30, lapsRemain: 10), Snap(), 30);

        Assert.True(plan.Available);
        Assert.Equal(0, plan.StopsPlanned);
        Assert.Null(plan.NextStopInLaps);
        Assert.Contains("sem paradas por combustível", plan.Summary);
        Assert.Contains("sem paradas por combustível", plan.ShortLine);
        Assert.Contains("o tanque dá as 10 voltas", plan.Summary);
    }

    [Fact]
    public void TanqueQuaseVazioPedeParadaJa()
    {
        var plan = RacePlanCalculator.Compute(Fuel(fuel: 1.0, lapsRemain: 20), Snap(), 30);

        Assert.True(plan.Available);
        Assert.True(plan.NextStopInLaps <= 1);
        Assert.Equal(30, plan.NextStopWindowFromLap);   // volta atual
        Assert.NotNull(plan.NextFuelLiters);
        Assert.True(plan.NextFuelLiters > 30);
    }

    [Fact]
    public void SemDadosParaMontarOPlanoExplicaOMotivo()
    {
        Assert.False(RacePlanCalculator.Compute(Fuel(), Snap(tank: null)).Available);
        Assert.Contains("tanque", RacePlanCalculator.Compute(Fuel(), Snap(tank: null)).UnavailableReason);

        Assert.False(RacePlanCalculator.Compute(Fuel(perLap: null), Snap()).Available);
        Assert.False(RacePlanCalculator.Compute(Fuel(lapsRemain: null), Snap()).Available);
        Assert.False(RacePlanCalculator.Compute(Fuel(fuel: null), Snap()).Available);
        Assert.False(RacePlanCalculator.Compute(Fuel(), Snap(mode: SourceMode.Disconnected)).Available);
        Assert.False(RacePlanCalculator.Compute(Fuel(), Snap(tank: 3)).Available);   // tanque menor que uma volta + margem
    }

    [Fact]
    public void PerguntasSobreOPlanoEntramNoInterpretador()
    {
        Assert.Equal(EngineerIntent.GetRacePlan, IntentParser.Parse("como está o plano?"));
        Assert.Equal(EngineerIntent.GetRacePlan, IntentParser.Parse("quantas paradas faltam?"));
        Assert.Equal(EngineerIntent.GetRacePlan, IntentParser.Parse("quando eu paro?"));
        Assert.Equal(EngineerIntent.GetRacePlan, IntentParser.Parse("qual a estratégia da corrida?"));
        Assert.Equal(EngineerIntent.GetRacePlan, IntentParser.Parse("quanto coloco no próximo pit?"));
        Assert.Equal(EngineerIntent.GetRacePlan, IntentParser.Parse("como eu termino a corrida?"));
        Assert.Equal(EngineerIntent.GetRacePlan, IntentParser.Parse("janela de parada"));
    }

    [Fact]
    public void EngenheiroRespondeOPlanoPeloEstado()
    {
        var state = new RaceEngineerState { Telemetry = Snap(), Fuel = Fuel(), Plan = RacePlanCalculator.Compute(Fuel(), Snap(), 30) };

        var answer = EngineerSpeech.Answer(EngineerIntent.GetRacePlan, state);

        Assert.Contains("2 paradas por combustível", answer);
        Assert.Contains("coloque 44 litros", answer);

        var semPlano = new RaceEngineerState { Plan = new RacePlan { Available = false, UnavailableReason = "ainda não tenho consumo por volta" } };
        Assert.Contains("Ainda não consigo montar o plano", EngineerSpeech.Answer(EngineerIntent.GetRacePlan, semPlano));
    }

    [Fact]
    public void ServicoCalculaOPlanoNoEstadoQuandoHaDados()
    {
        var engineer = new RaceEngineerService(marginLaps: 0.5) { PitLossSeconds = 30 };
        // volta completa: consumo 2,4 L; sessão de corrida com 40 voltas restantes e tanque de 46 L
        engineer.Process(Snap(tank: 46) with { FuelLiters = 30, Lap = 3, LapCurrentSec = 0.2, LapBestSec = 90, LapLastSec = 90, FuelUsePerHour = 96, SessionLapsRemainEx = 40 });
        var state = engineer.Process(Snap(tank: 46) with { FuelLiters = 27.6, Lap = 4, LapCurrentSec = 5, LapBestSec = 90, LapLastSec = 90, FuelUsePerHour = 96, SessionLapsRemainEx = 39 });

        Assert.True(state.Plan.Available);
        Assert.True(state.Plan.StopsPlanned >= 2);
        Assert.Contains("Plano para as", state.Plan.Summary);
    }

    // ---- oferta proativa do plano ----

    [Theory]
    [InlineData("sim", PlanAnswer.Yes)]
    [InlineData("pode falar", PlanAnswer.Yes)]
    [InlineData("quero, por favor", PlanAnswer.Yes)]
    [InlineData("manda ver", PlanAnswer.Yes)]
    [InlineData("claro que sim", PlanAnswer.Yes)]
    [InlineData("não", PlanAnswer.No)]
    [InlineData("nao quero", PlanAnswer.No)]
    [InlineData("agora não", PlanAnswer.No)]
    [InlineData("depois", PlanAnswer.No)]
    [InlineData("dispensa", PlanAnswer.No)]
    [InlineData("quanto combustível tenho", PlanAnswer.Unrelated)]
    [InlineData("coloca 30 litros no box", PlanAnswer.Unrelated)]
    [InlineData("", PlanAnswer.Unrelated)]
    public void InterpretaRespostaDaOferta(string text, PlanAnswer expected)
    {
        Assert.Equal(expected, PlanOfferCoordinator.InterpretAnswer(text));
    }

    [Fact]
    public void OfertaAconteceUmaVezNaCorridaComPlanoDisponivel()
    {
        var coordinator = new PlanOfferCoordinator();
        var plan = RacePlanCalculator.Compute(Fuel(), Snap(), 30);

        Assert.False(coordinator.ShouldOffer(Snap() with { SessionKind = SessionKind.Practice, Lap = 3 }, plan));
        Assert.False(coordinator.ShouldOffer(Snap(lap: 1), plan));
        Assert.False(coordinator.ShouldOffer(Snap(lap: 2) with { OnTrack = false }, plan));
        Assert.False(coordinator.ShouldOffer(Snap(lap: 2) with { OnPitRoad = true }, plan));
        Assert.False(coordinator.ShouldOffer(Snap(lap: 2), new RacePlan { Available = false }));

        Assert.True(coordinator.ShouldOffer(Snap(lap: 2), plan));
        coordinator.MarkOffered();
        Assert.False(coordinator.ShouldOffer(Snap(lap: 3), plan));

        // outra pista = outra sessao: pode oferecer de novo
        Assert.True(coordinator.ShouldOffer(Snap(lap: 2) with { TrackName = "Interlagos" }, plan));
    }
}
