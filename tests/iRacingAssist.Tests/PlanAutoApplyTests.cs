using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Tests;

/// <summary>Aplicacao automatica do plano no box (marcar combustivel/pneus da proxima parada e re-marcar depois).</summary>
public class PlanAutoApplyTests
{
    private static TelemetrySnapshot Snap(int lap = 30, double? pitFuel = null, int? pitFlags = 0, bool onTrack = true, bool onPitRoad = false,
        SourceMode mode = SourceMode.IRacing, double tank = 46) =>
        TestData.Race(lap: lap) with
        {
            Mode = mode,
            Lap = lap,
            OnTrack = onTrack,
            OnPitRoad = onPitRoad,
            InGarage = false,
            FuelTankMaxLiters = tank,
            FuelLiters = 30,
            PitSvcFuelLiters = pitFuel,
            PitSvcFlags = pitFlags,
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

    private sealed class Ctx
    {
        public FakeSender Sender { get; } = new();
        public List<string> Announcements { get; } = new();
        public PitCommandDispatcher Dispatcher { get; set; } = null!;
        public PlanAutoApplier Auto { get; set; } = null!;
        public RaceEngineerState State { get; set; } = new();

        public void SetState(TelemetrySnapshot snapshot, FuelPlan fuel)
        {
            State = new RaceEngineerState
            {
                Telemetry = snapshot,
                Fuel = fuel,
                Plan = RacePlanCalculator.Compute(fuel, snapshot, 30),
            };
        }
    }

    private static Ctx Build(FuelPlan? fuel = null, TelemetrySnapshot? snapshot = null, bool enabled = true, bool markTires = false)
    {
        var ctx = new Ctx();
        ctx.Dispatcher = new PitCommandDispatcher(ctx.Sender, () => ctx.State, () => ChatMacroLibrary.FromIni(""), TimeSpan.FromSeconds(2));
        ctx.Auto = new PlanAutoApplier(ctx.Dispatcher, () => ctx.State) { AutoApplyEnabled = enabled, MarkTires = markTires };
        ctx.Auto.Announced += m => ctx.Announcements.Add(m);
        ctx.SetState(snapshot ?? Snap(), fuel ?? Fuel());
        return ctx;
    }

    [Fact]
    public void ArmarMarcaOCombustivelDaProximaParada()
    {
        var ctx = Build();

        var ok = ctx.Auto.TryArm(out var msg);

        Assert.True(ok);
        Assert.True(ctx.Auto.Armed);
        Assert.Contains("Próxima parada já marcada: 44 litros", msg);
        Assert.Contains((CarCommandKind.Fuel, 44), ctx.Sender.PitCommands);
        Assert.Equal(CommandState.Sent, ctx.Dispatcher.Last.State);
    }

    [Fact]
    public void ArmarComPneusMarcaOsQuatroPneusJunto()
    {
        var ctx = Build(markTires: true);

        var ok = ctx.Auto.TryArm(out var msg);

        Assert.True(ok);
        Assert.Contains("e troca dos 4 pneus", msg);
        Assert.Contains((CarCommandKind.Fuel, 44), ctx.Sender.PitCommands);
        Assert.Contains((CarCommandKind.ClearTires, 0), ctx.Sender.PitCommands);
        Assert.Contains((CarCommandKind.LeftFront, 0), ctx.Sender.PitCommands);
        Assert.Contains((CarCommandKind.RightRear, 0), ctx.Sender.PitCommands);
    }

    [Fact]
    public void ComAutoDesligadoNaoMarcaNadaEExplica()
    {
        var ctx = Build(enabled: false);

        var ok = ctx.Auto.TryArm(out var msg);

        Assert.False(ok);
        Assert.False(ctx.Auto.Armed);
        Assert.Empty(ctx.Sender.PitCommands);
        Assert.Contains("APLICAR PLANO NO BOX", msg);
    }

    [Fact]
    public void SemPlanoDisponivelOuForaDoCarroNaoArma()
    {
        var semPlano = Build(fuel: Fuel(perLap: null));
        Assert.False(semPlano.Auto.TryArm(out var msg1));
        Assert.Contains("Ainda não consigo aplicar o plano", msg1);
        Assert.Empty(semPlano.Sender.PitCommands);

        var foraDoCarro = Build(snapshot: Snap(onTrack: false, onPitRoad: false));
        Assert.False(foraDoCarro.Auto.TryArm(out var msg2));
        Assert.Contains("dentro do carro", msg2);
        Assert.Empty(foraDoCarro.Sender.PitCommands);
    }

    [Fact]
    public void PlanoSemParadasNaoMandaComando()
    {
        var ctx = Build(fuel: Fuel(fuel: 30, lapsRemain: 10));

        var ok = ctx.Auto.TryArm(out var msg);

        Assert.True(ok);
        Assert.Contains("não tem paradas por combustível", msg);
        Assert.Empty(ctx.Sender.PitCommands);
    }

    [Fact]
    public void BoxJaMarcadoNaoReenvia()
    {
        var ctx = Build();
        ctx.Auto.TryArm(out _);
        var sent = ctx.Sender.PitCommands.Count;

        ctx.State = ctx.State with { Telemetry = Snap(pitFuel: 44, pitFlags: PitServiceFlags.Fuel) };
        ctx.Auto.OnSnapshot(ctx.State.Telemetry);

        Assert.Equal(sent, ctx.Sender.PitCommands.Count);
        Assert.Empty(ctx.Announcements);
    }

    [Fact]
    public void VariacaoPequenaNoPlanoNaoFicaReenviando()
    {
        var ctx = Build();
        ctx.Auto.TryArm(out _);
        var sent = ctx.Sender.PitCommands.Count;

        // marcado 44 L; o plano passou a pedir 45 L (variacao de 1 L) -> nao reenvia
        var marked = Snap(pitFuel: 44, pitFlags: PitServiceFlags.Fuel);
        ctx.State = ctx.State with { Telemetry = marked };
        ctx.Auto.OnSnapshot(marked);

        Assert.Equal(sent, ctx.Sender.PitCommands.Count);
        Assert.Empty(ctx.Announcements);
    }

    [Fact]
    public void DepoisDaParadaRemarcaAProximaComNovoLitro()
    {
        var ctx = Build();
        ctx.Auto.TryArm(out _);
        var before = ctx.Sender.PitCommands.Count;

        // parada feita: tanque encheu (45 L), PitSv zerado, 30 voltas restantes
        var after = Snap(lap: 42, pitFuel: 0, pitFlags: 0);
        ctx.SetState(after, Fuel(fuel: 45, lapsRemain: 30));
        ctx.Auto.OnSnapshot(after);

        Assert.True(ctx.Sender.PitCommands.Count > before);
        Assert.Equal((CarCommandKind.Fuel, 29), ctx.Sender.PitCommands[^1]);
        Assert.Contains(ctx.Announcements, a => a.Contains("Atualizei a próxima parada: 29 litros"));
    }

    [Fact]
    public void NaRuaDeBoxNaoMexeNoBox()
    {
        var ctx = Build();
        ctx.Auto.TryArm(out _);
        var sent = ctx.Sender.PitCommands.Count;

        var pit = Snap(pitFuel: 0, pitFlags: 0, onPitRoad: true);
        ctx.State = ctx.State with { Telemetry = pit };
        ctx.Auto.OnSnapshot(pit);

        Assert.Equal(sent, ctx.Sender.PitCommands.Count);
        Assert.Empty(ctx.Announcements);
    }

    [Fact]
    public void ComandoManualDoPilotoPausaAAplicacao()
    {
        var ctx = Build();
        ctx.Auto.TryArm(out _);
        var sent = ctx.Sender.PitCommands.Count;

        ctx.Auto.OnManualCommand(CarRequestKind.FuelExact);
        Assert.False(ctx.Auto.Armed);
        Assert.Contains(ctx.Announcements, a => a.Contains("Pausei a aplicação automática"));

        var pit = Snap(pitFuel: 0, pitFlags: 0, lap: 40);
        ctx.SetState(pit, Fuel(lapsRemain: 25));
        ctx.Auto.OnSnapshot(pit);
        Assert.Equal(sent, ctx.Sender.PitCommands.Count);
    }

    [Fact]
    public void ComandoQueNaoMexeNoBoxNaoPausa()
    {
        var ctx = Build();
        ctx.Auto.TryArm(out _);

        ctx.Auto.OnManualCommand(CarRequestKind.ChatMacro);

        Assert.True(ctx.Auto.Armed);
    }
}
