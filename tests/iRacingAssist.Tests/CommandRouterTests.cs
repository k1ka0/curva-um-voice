using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Engineer;

namespace iRacingAssist.Tests;

public class CommandRouterTests
{
    private static CommandRouter Build(double fuel = 18.5, int lapsRemain = 9, int samples = 2, double perLap = 2.4)
    {
        var (router, _, _, _) = BuildWithDispatcher(fuel, lapsRemain, samples, perLap);
        return router;
    }

    private static (CommandRouter Router, PitCommandDispatcher Dispatcher, FakeSender Sender, RaceEngineerService Engineer)
        BuildWithDispatcher(double fuel = 18.5, int lapsRemain = 9, int samples = 2, double perLap = 2.4)
    {
        var engineer = new RaceEngineerService(marginLaps: 0.5);
        var lap = 1;
        var f = fuel + perLap * samples;
        engineer.Process(TestData.Race(fuel: f, lap: lap));
        for (var i = 0; i < samples; i++)
        {
            lap++;
            f -= perLap;
            engineer.Process(TestData.Race(fuel: f, lap: lap, lapsRemain: lapsRemain));
        }

        var sender = new FakeSender();
        var macros = ChatMacroLibrary.FromIni("""
[Autochat Messages]
AutoChatStr1=Pitting In$
AutoChatStr2=Pitting Out$
AutoChatStr5=Sorry!$
""");
        var dispatcher = new PitCommandDispatcher(sender, () => engineer.State, () => macros);
        return (new CommandRouter(engineer, dispatcher), dispatcher, sender, engineer);
    }

    [Fact]
    public void QuantoCombustivel_FalaOsLitros()
    {
        var result = Build().Route("Engenheiro, quanto combustível tenho?");

        Assert.True(result.Understood);
        Assert.Equal(EngineerIntent.GetFuelLevel, result.Intent);
        Assert.Contains("18,5 litros", result.Answer);
    }

    [Fact]
    public void ConsigoTerminar_DizQueNao()
    {
        var result = Build().Route("Consigo terminar a corrida?");

        Assert.Equal(EngineerIntent.CanFinishRace, result.Intent);
        Assert.StartsWith("Não.", result.Answer);
        Assert.Contains("Faltam 9 voltas", result.Answer);
        Assert.Contains("Vão faltar 4,3 litros", result.Answer);
    }

    [Fact]
    public void ConsigoTerminar_DizQueSim()
    {
        var result = Build(fuel: 30, lapsRemain: 9).Route("Dá pra terminar?");

        Assert.StartsWith("Sim.", result.Answer);
    }

    [Fact]
    public void Autonomia_InformaVoltas()
    {
        var result = Build().Route("Quantas voltas consigo fazer?");

        Assert.Equal(EngineerIntent.GetAutonomy, result.Intent);
        Assert.Contains("mais 7 voltas", result.Answer);
        Assert.Contains("não dá para terminar", result.Answer);
    }

    [Fact]
    public void Farol_SemComandoNaSdk()
    {
        var result = Build().Route("Liga o farol");

        Assert.Equal(EngineerIntent.VehicleControlUnsupported, result.Intent);
        Assert.Contains("não expõe", result.Answer);
    }

    [Fact]
    public void FraseDesconhecida_NaoEntendido()
    {
        var result = Build().Route("Fala alguma coisa aleatória aqui");

        Assert.False(result.Understood);
        Assert.Contains("Não entendi", result.Answer);
    }

    [Fact]
    public void SemDados_NaoInventaNumeros()
    {
        var engineer = new RaceEngineerService();
        var result = new CommandRouter(engineer).Route("Quanto combustível tenho?");

        Assert.Contains("Ainda não tenho leitura", result.Answer);
        Assert.DoesNotContain("litros de combustível", result.Answer);
    }

    [Fact]
    public void TemposDeVolta_FalaUltimaEMelhor()
    {
        var engineer = new RaceEngineerService();
        engineer.Process(TestData.Race(lap: 2, bestLap: 92.5) with { LapLastSec = 93.104 });

        var answer = new CommandRouter(engineer).Route("Qual minha melhor volta?").Answer;

        Assert.Contains("1:32.500", answer);
        Assert.Contains("1:33.104", answer);
    }

    [Fact]
    public void SessaoEposicao_RespondemComDados()
    {
        var router = Build();
        var session = router.Route("Qual circuito é esse?").Answer;
        var position = router.Route("Em que posição estou?").Answer;

        Assert.Contains("Autódromo José Carlos Pace", session);
        Assert.Contains("quarto lugar", position);
        Assert.Contains("entre 12 carros", position);
    }

    [Fact]
    public void BoxStatus_FalaOQueEstaMarcado()
    {
        var engineer = new RaceEngineerService();
        engineer.Process(TestData.Race() with { PitSvcFlags = 0x13, PitSvcFuelLiters = 30 });

        var answer = new CommandRouter(engineer).Route("O que está marcado no box?").Answer;

        Assert.Contains("30 L", answer);
        Assert.Contains("pneus LF RF", answer);
    }

    [Fact]
    public void ColocaLitros_EnviaFuelSemDizerQueJaFoiConfirmado()
    {
        var (router, _, sender, _) = BuildWithDispatcher();

        var result = router.Route("Coloca 25 litros no próximo pit");

        Assert.Equal(EngineerIntent.CarCommand, result.Intent);
        Assert.StartsWith("Copiado. 25 litros no box.", result.Answer);
        Assert.Contains("aguardando a confirmação", result.Answer);
        Assert.DoesNotContain("Confirmado", result.Answer);
        Assert.Equal((CarCommandKind.Fuel, 25), sender.LastPit);
    }

    [Fact]
    public void TrocaOsQuatroPneus_EnviaClearTiresEDepoisCadaPneu()
    {
        var (router, _, sender, _) = BuildWithDispatcher();

        var result = router.Route("Troca os 4 pneus");

        Assert.Equal(EngineerIntent.CarCommand, result.Intent);
        Assert.Contains("Troca dos 4 pneus", result.Answer);
        Assert.Equal(
            new[] { CarCommandKind.ClearTires, CarCommandKind.LeftFront, CarCommandKind.RightFront, CarCommandKind.LeftRear, CarCommandKind.RightRear },
            sender.PitCommands.Select(x => x.Kind).ToArray());
    }

    [Fact]
    public void TrocaSoDianteiros_EnviaApenasLF_RF()
    {
        var (router, _, sender, _) = BuildWithDispatcher();

        router.Route("Troca só os pneus dianteiros");

        Assert.Equal(
            new[] { CarCommandKind.ClearTires, CarCommandKind.LeftFront, CarCommandKind.RightFront },
            sender.PitCommands.Select(x => x.Kind).ToArray());
    }

    [Fact]
    public void AbasteceAteOFim_CalculaComEstadoEEnvia()
    {
        var (router, _, sender, _) = BuildWithDispatcher(fuel: 18.5, lapsRemain: 9);

        var result = router.Route("Abastece até o fim");

        // (9 + 0.5) * 2.4 - 18.5 = 4.3 -> ceil = 5 L
        Assert.Equal(EngineerIntent.CarCommand, result.Intent);
        Assert.Contains("5 litros", result.Answer);
        Assert.Equal((CarCommandKind.Fuel, 5), sender.LastPit);
    }

    [Fact]
    public void AbasteceAteOFim_QuandoJaDa_CancelaAbastecimento()
    {
        var (router, _, sender, _) = BuildWithDispatcher(fuel: 40, lapsRemain: 9);

        var result = router.Route("Abastece até o fim");

        Assert.Contains("já dá até o fim", result.Answer);
        Assert.Equal((CarCommandKind.ClearFuel, 0), sender.LastPit);
    }

    [Fact]
    public void AvisaEntradaNoPit_DisparaMacroDoAppIni()
    {
        var (router, _, sender, _) = BuildWithDispatcher();

        var result = router.Route("Avisa que vou entrar no pit");

        Assert.Equal(EngineerIntent.ChatCommand, result.Intent);
        Assert.Contains("Pitting In", result.Answer);
        Assert.Equal(0, sender.LastChatSlot);   // AutoChatStr1 -> indice zero-based 0
    }

    [Fact]
    public void AvisaChatSemAtalho_RecusaComMensagem()
    {
        var (router, _, sender, _) = BuildWithDispatcher();

        var result = router.Route("Boa corrida");

        Assert.Equal(EngineerIntent.ChatCommand, result.Intent);
        Assert.Contains("Não tenho atalho de chat", result.Answer);
        Assert.Null(sender.LastChatSlot);
    }

    [Fact]
    public void ComandoDeBox_SemPilotoNoCarro_Erecusado()
    {
        var engineer = new RaceEngineerService();
        engineer.Process(TestData.Race() with { OnTrack = false, OnPitRoad = false, InGarage = true });
        var sender = new FakeSender();
        var dispatcher = new PitCommandDispatcher(sender, () => engineer.State, () => ChatMacroLibrary.FromIni(""));
        var router = new CommandRouter(engineer, dispatcher);

        var result = router.Route("Coloca 30 litros");

        Assert.Equal(EngineerIntent.CarCommand, result.Intent);
        Assert.Contains("piloto dentro do carro", result.Answer);
        Assert.Empty(sender.PitCommands);
    }

    [Fact]
    public void ComandoDeBox_SemSimulador_Erecusado()
    {
        var engineer = new RaceEngineerService();
        engineer.Process(new Core.Telemetry.TelemetrySnapshot { Mode = Core.Telemetry.SourceMode.Disconnected });
        var sender = new FakeSender();
        var dispatcher = new PitCommandDispatcher(sender, () => engineer.State, () => ChatMacroLibrary.FromIni(""));
        var router = new CommandRouter(engineer, dispatcher);

        var result = router.Route("Coloca 30 litros");

        Assert.Contains("Sem conexão com o iRacing", result.Answer);
        Assert.Empty(sender.PitCommands);
    }
}
