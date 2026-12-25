using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Engineer;

namespace iRacingAssist.Tests;

public class CommandRouterTests
{
    private static CommandRouter Build(double fuel = 18.5, int lapsRemain = 9)
    {
        var engineer = new RaceEngineerService(marginLaps: 0.5);
        var lap = 1;
        var f = fuel + 4.8;
        engineer.Process(TestData.Race(fuel: f, lap: lap));
        engineer.Process(TestData.Race(fuel: f - 2.4, lap: ++lap));
        engineer.Process(TestData.Race(fuel: f - 4.8, lap: ++lap, lapsRemain: lapsRemain));
        return new CommandRouter(engineer);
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
    public void ComandoDePit_AindaNaoSuportado()
    {
        var result = Build().Route("Coloca 25 litros no próximo pit");

        Assert.Equal(EngineerIntent.PitCommandUnsupported, result.Intent);
        Assert.Contains("Ainda não consigo alterar o pit stop", result.Answer);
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
        var result = Build().Route("Onde estou perdendo tempo?");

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
}
