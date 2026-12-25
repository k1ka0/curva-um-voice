using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Engineer;

namespace iRacingAssist.Tests;

/// <summary>Comandos do SDK fora do box/chat: gravacao de telemetria (.ibt) e recarregar texturas.</summary>
public class SdkCommandsTests
{
    private static (CommandRouter Router, FakeSender Sender, PitCommandDispatcher Dispatcher, RaceEngineerService Engineer) Build(bool onTrack)
    {
        var engineer = new RaceEngineerService(marginLaps: 0.5);
        engineer.Process(TestData.Race(fuel: 18.5, lap: 3) with { OnTrack = onTrack, OnPitRoad = false });
        var sender = new FakeSender();
        var dispatcher = new PitCommandDispatcher(sender, () => engineer.State, () => ChatMacroLibrary.FromIni(""), TimeSpan.FromSeconds(2));
        return (new CommandRouter(engineer, dispatcher), sender, dispatcher, engineer);
    }

    [Theory]
    [InlineData("começa a gravar a telemetria", "TelemetryStart")]
    [InlineData("comeca a gravar", "TelemetryStart")]
    [InlineData("inicia a gravação da telemetria", "TelemetryStart")]
    [InlineData("para de gravar a telemetria", "TelemetryStop")]
    [InlineData("encerra a gravação", "TelemetryStop")]
    [InlineData("recarrega as texturas", "ReloadTextures")]
    [InlineData("atualiza as pinturas", "ReloadTextures")]
    public void Parser_ReconheceOsComandosDoSdk(string frase, string kind)
    {
        Assert.True(CarCommandParser.TryParse(frase, out var request), frase);
        Assert.Equal(kind, request.Kind.ToString());
    }

    [Fact]
    public void ComecarAGravar_MandaTelemCommandStartEMesmoForaDoCarro()
    {
        var (router, sender, _, _) = Build(onTrack: false);

        var result = router.Route("começa a gravar a telemetria");

        Assert.True(result.Understood);
        Assert.Equal(new[] { 1 }, sender.TelemCommands);
        Assert.Contains("Gravação de telemetria iniciada", result.Answer);
        Assert.Equal(CommandState.Sent, result.Feedback!.State);
    }

    [Fact]
    public void PararDeGravar_MandaTelemCommandStop()
    {
        var (router, sender, _, _) = Build(onTrack: true);

        var result = router.Route("para de gravar a telemetria");

        Assert.True(result.Understood);
        Assert.Equal(new[] { 0 }, sender.TelemCommands);
        Assert.Contains("encerrada", result.Answer);
    }

    [Fact]
    public void RecarregarTexturas_MandaReloadTexturesModoAll()
    {
        var (router, sender, _, _) = Build(onTrack: false);

        var result = router.Route("recarrega as texturas");

        Assert.True(result.Understood);
        Assert.Equal((0, 0), Assert.Single(sender.ReloadTextureCalls));
        Assert.Contains("Texturas recarregadas", result.Answer);
    }

    [Fact]
    public void ComandoNaoAceitoPeloSimulador_ViraRejeitado()
    {
        var (router, sender, _, _) = Build(onTrack: true);
        sender.Accept = false;

        var result = router.Route("recarrega as texturas");

        Assert.Equal(CommandState.Rejected, result.Feedback!.State);
        Assert.Contains("não aceitou", result.Answer);
    }

    [Fact]
    public void FraseComposta_MisturaComandoDeBoxESdk()
    {
        var (router, sender, _, _) = Build(onTrack: true);

        var result = router.Route("coloca 25 litros no box e começa a gravar a telemetria");

        Assert.True(result.Understood);
        Assert.Equal((CarCommandKind.Fuel, 25), sender.LastPit);
        Assert.Equal(new[] { 1 }, sender.TelemCommands);
        Assert.Contains("25 litros", result.Answer);
        Assert.Contains("telemetria iniciada", result.Answer);
    }
}
