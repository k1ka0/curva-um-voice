using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Telemetry;
using iRacingAssist.Telemetry;

namespace iRacingAssist.Tests;

public class SimulatedSenderTests
{
    [Fact]
    public void SimuladorAceitaComandosERefleteNaLeitura()
    {
        var sim = new SimulatedTelemetrySource();
        Assert.True(sim.IsDemo);

        sim.SendPitCommand(CarCommandKind.Fuel, 30);
        sim.SendPitCommand(CarCommandKind.LeftFront, 0);
        sim.SendPitCommand(CarCommandKind.FastRepair, 0);

        var snapshot = sim.Read();
        Assert.Equal(0x10 | 0x01 | 0x40, snapshot.PitSvcFlags);
        Assert.Equal(30, snapshot.PitSvcFuelLiters);
    }

    [Fact]
    public void SimuladorRespeitaClearEClearTires()
    {
        var sim = new SimulatedTelemetrySource();
        sim.SendPitCommand(CarCommandKind.Fuel, 20);
        sim.SendPitCommand(CarCommandKind.LeftRear, 0);
        sim.SendPitCommand(CarCommandKind.RightRear, 0);

        sim.SendPitCommand(CarCommandKind.ClearTires, 0);
        Assert.Equal(0x10, sim.Read().PitSvcFlags);

        sim.SendPitCommand(CarCommandKind.ClearFuel, 0);
        Assert.Equal(0, sim.Read().PitSvcFlags);
        Assert.Equal(0, sim.Read().PitSvcFuelLiters);
    }

    [Fact]
    public void SimuladorAceitaMacroDeChatNos15Slots()
    {
        var sim = new SimulatedTelemetrySource();
        Assert.True(sim.SendChatMacro(0));
        Assert.True(sim.SendChatMacro(14));
        Assert.False(sim.SendChatMacro(15));
        Assert.False(sim.SendChatMacro(-1));
    }

    [Fact]
    public void FluxoCompleto_ComandoConfirmadoPeloSimulador()
    {
        var sim = new SimulatedTelemetrySource();
        var engineer = new Core.Engineer.RaceEngineerService();
        engineer.Process(sim.Read());
        var dispatcher = new PitCommandDispatcher(sim, () => engineer.State, () => ChatMacroLibrary.FromIni(""));

        var feedback = dispatcher.Execute(new CarRequest { Kind = CarRequestKind.FuelExact, Liters = 18, Description = "18 litros no box" });
        Assert.Equal(CommandState.Sent, feedback.State);

        engineer.Process(sim.Read());
        dispatcher.OnSnapshot(engineer.State.Telemetry);

        Assert.Equal(CommandState.Confirmed, dispatcher.Last.State);
        Assert.Equal(0x10, engineer.State.Telemetry.PitSvcFlags);
    }

    [Fact]
    public void Broadcast_PackDoComandoDeCombustivel()
    {
        // pit_command (9), modo fuel (2), 30 litros
        var (w, l) = IRacingBroadcastSender.Pack(9, 2, 30);
        Assert.Equal(0x00020009u, w);
        Assert.Equal(30u, l);

        // chat_command (8), modo macro (0), slot zero-based 3
        var (wChat, lChat) = IRacingBroadcastSender.Pack(8, 0, 3);
        Assert.Equal(0x00000008u, wChat);
        Assert.Equal(3u, lChat);

        // composto de pneu: pit_command (9), modo tc (12), composto 1
        var (wTc, lTc) = IRacingBroadcastSender.Pack(9, 12, 1);
        Assert.Equal(0x000C0009u, wTc);
        Assert.Equal(1u, lTc);
    }

    [Fact]
    public void Broadcast_TelemCommandEReloadTextures_SaoEmpacotadosComoNoHeader()
    {
        // telem_command (10), modo start (1), var2 = 0
        var (wStart, lStart) = IRacingBroadcastSender.Pack(10, 1, 0);
        Assert.Equal(0x0001000Au, wStart);
        Assert.Equal(0u, lStart);

        // telem_command (10), modo stop (0)
        var (wStop, _) = IRacingBroadcastSender.Pack(10, 0, 0);
        Assert.Equal(0x0000000Au, wStop);

        // reload_textures (7), modo all (0), carIdx 0
        var (wReload, lReload) = IRacingBroadcastSender.Pack(7, 0, 0);
        Assert.Equal(0x00000007u, wReload);
        Assert.Equal(0u, lReload);
    }

    [Fact]
    public void ElevationGuard_NaoLancaExcecao()
    {
        _ = ElevationGuard.IsCurrentProcessElevated();
        _ = ElevationGuard.IsSimElevated();
    }
}
