using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Engineer;

namespace iRacingAssist.Tests;

public class PitCommandDispatcherTests
{
    private static (PitCommandDispatcher Dispatcher, FakeSender Sender, RaceEngineerService Engineer, List<CommandFeedback> Events) Build(TimeSpan? window = null)
    {
        var engineer = new RaceEngineerService(marginLaps: 0.5);
        engineer.Process(TestData.Race(fuel: 18.5, lap: 3) with { OnTrack = true });
        var sender = new FakeSender();
        var events = new List<CommandFeedback>();
        var dispatcher = new PitCommandDispatcher(sender, () => engineer.State, () => ChatMacroLibrary.FromIni(""), window ?? TimeSpan.FromSeconds(2));
        dispatcher.Changed += f => events.Add(f);
        return (dispatcher, sender, engineer, events);
    }

    private static CarRequest Fuel(int liters) => new() { Kind = CarRequestKind.FuelExact, Liters = liters, Description = $"{liters} litros no box" };

    [Fact]
    public void EnviarCombustivel_FicaSentEAteAguardarConfirmacao()
    {
        var (dispatcher, sender, _, events) = Build();

        var feedback = dispatcher.Execute(Fuel(30));

        Assert.Equal(CommandState.Sent, feedback.State);
        Assert.StartsWith("Copiado. 30 litros no box.", feedback.Message);
        Assert.Equal((CarCommandKind.Fuel, 30), sender.LastPit);
        Assert.Single(events);
    }

    [Fact]
    public void TelemetriaReflete_Confirma()
    {
        var (dispatcher, _, engineer, events) = Build();
        dispatcher.Execute(Fuel(30));

        dispatcher.OnSnapshot(engineer.State.Telemetry with { PitSvcFlags = 0x10, PitSvcFuelLiters = 30 });

        Assert.Equal(CommandState.Confirmed, dispatcher.Last.State);
        Assert.Contains("Confirmado pelo simulador", dispatcher.Last.Message);
        Assert.Equal(2, events.Count);
    }

    [Fact]
    public void TelemetriaNaoReflete_NaoConfirma()
    {
        var (dispatcher, _, engineer, _) = Build();
        dispatcher.Execute(Fuel(30));

        dispatcher.OnSnapshot(engineer.State.Telemetry with { PitSvcFlags = 0, PitSvcFuelLiters = 0 });

        Assert.Equal(CommandState.Sent, dispatcher.Last.State);   // ainda dentro da janela
    }

    [Fact]
    public void ForaDaJanela_ViraNaoConfirmado()
    {
        var (dispatcher, _, engineer, _) = Build(TimeSpan.FromMilliseconds(40));
        dispatcher.Execute(Fuel(30));
        Thread.Sleep(90);

        dispatcher.OnSnapshot(engineer.State.Telemetry);

        Assert.Equal(CommandState.NotConfirmed, dispatcher.Last.State);
        Assert.Contains("não confirmou", dispatcher.Last.Message);
    }

    [Fact]
    public void ValorDeCombustivelDiferente_NaoConfirma()
    {
        var (dispatcher, _, engineer, _) = Build(TimeSpan.FromMilliseconds(40));
        dispatcher.Execute(Fuel(30));
        Thread.Sleep(90);

        dispatcher.OnSnapshot(engineer.State.Telemetry with { PitSvcFlags = 0x10, PitSvcFuelLiters = 12 });

        Assert.Equal(CommandState.NotConfirmed, dispatcher.Last.State);
    }

    [Fact]
    public void ConfirmaUmaVezSo()
    {
        var (dispatcher, _, engineer, events) = Build();
        dispatcher.Execute(Fuel(30));
        var confirmed = engineer.State.Telemetry with { PitSvcFlags = 0x10, PitSvcFuelLiters = 30 };

        dispatcher.OnSnapshot(confirmed);
        dispatcher.OnSnapshot(confirmed);
        dispatcher.OnSnapshot(confirmed);

        Assert.Equal(2, events.Count);   // Sent + Confirmed, nada depois
    }

    [Fact]
    public void SemPilotoNoCarro_ErecusadoSemEnviar()
    {
        var (dispatcher, sender, engineer, _) = Build();
        engineer.Process(engineer.State.Telemetry with { OnTrack = false, OnPitRoad = false });

        var feedback = dispatcher.Execute(Fuel(30));

        Assert.Equal(CommandState.Rejected, feedback.State);
        Assert.Contains("piloto dentro do carro", feedback.Message);
        Assert.Empty(sender.PitCommands);
    }

    [Fact]
    public void ValorForaDoLimite_Erecusado()
    {
        var (dispatcher, sender, _, _) = Build();

        var feedback = dispatcher.Execute(Fuel(500));

        Assert.Equal(CommandState.Rejected, feedback.State);
        Assert.Contains("entre 1 e 300 litros", feedback.Message);
        Assert.Empty(sender.PitCommands);
    }

    [Fact]
    public void EnvioRecusadoPeloSimulador_Erecusado()
    {
        var (dispatcher, sender, _, _) = Build();
        sender.Accept = false;

        var feedback = dispatcher.Execute(Fuel(30));

        Assert.Equal(CommandState.Rejected, feedback.State);
        Assert.Contains("não aceitou", feedback.Message);
    }

    [Fact]
    public void CompostoDePneu_NaoPrometeConfirmacao()
    {
        var (dispatcher, sender, _, _) = Build();

        var feedback = dispatcher.Execute(new CarRequest { Kind = CarRequestKind.TireCompound, CompoundIndex = 1, Description = "composto de chuva" });

        Assert.Equal(CommandState.Sent, feedback.State);
        Assert.Contains("não tem confirmação pela telemetria", feedback.Message);
        Assert.Equal((CarCommandKind.TireCompound, 1), sender.LastPit);
    }

    [Fact]
    public void LimparTudo_EsperaFlagsZerados()
    {
        var (dispatcher, _, engineer, _) = Build();
        dispatcher.Execute(new CarRequest { Kind = CarRequestKind.ClearAll, Description = "tudo limpo no box" });

        dispatcher.OnSnapshot(engineer.State.Telemetry with { PitSvcFlags = 0x0F });
        Assert.Equal(CommandState.Sent, dispatcher.Last.State);

        dispatcher.OnSnapshot(engineer.State.Telemetry with { PitSvcFlags = 0 });
        Assert.Equal(CommandState.Confirmed, dispatcher.Last.State);
    }
}
