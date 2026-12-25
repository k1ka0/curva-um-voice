using iRacingAssist.Core.Commands;

namespace iRacingAssist.Tests;

public class IntentParserTests
{
    [Theory]
    [InlineData("Engenheiro, quanto combustível tenho?")]
    [InlineData("Quanto tenho de gasolina?")]
    [InlineData("Quanto combustível resta?")]
    [InlineData("Qual meu combustível?")]
    [InlineData("Quantos litros tenho?")]
    public void Combustivel_TodasAsFrasesEquivalentes(string text)
    {
        Assert.Equal(EngineerIntent.GetFuelLevel, IntentParser.Parse(text));
    }

    [Theory]
    [InlineData("Consigo terminar a corrida?")]
    [InlineData("Dá pra terminar?")]
    [InlineData("Vou precisar abastecer?")]
    [InlineData("Preciso abastecer?")]
    public void ConsigoTerminar(string text)
    {
        Assert.Equal(EngineerIntent.CanFinishRace, IntentParser.Parse(text));
    }

    [Theory]
    [InlineData("Quantas voltas consigo fazer?")]
    [InlineData("Qual minha autonomia?")]
    [InlineData("Quantas voltas dá?")]
    public void Autonomia(string text)
    {
        Assert.Equal(EngineerIntent.GetAutonomy, IntentParser.Parse(text));
    }

    [Theory]
    [InlineData("Quanto falta de combustível?")]
    [InlineData("Quanto preciso para terminar?")]
    [InlineData("Quanto colocar?")]
    public void CombustivelAteOFim(string text)
    {
        Assert.Equal(EngineerIntent.GetFuelToEnd, IntentParser.Parse(text));
    }

    [Theory]
    [InlineData("Qual minha melhor volta?")]
    [InlineData("Qual meu tempo na última volta?")]
    public void TemposDeVolta(string text)
    {
        Assert.Equal(EngineerIntent.GetLapTimes, IntentParser.Parse(text));
    }

    [Theory]
    [InlineData("Qual a minha posição?")]
    [InlineData("Em que posição estou?")]
    public void Posicao(string text)
    {
        Assert.Equal(EngineerIntent.GetPosition, IntentParser.Parse(text));
    }

    [Theory]
    [InlineData("Que sessão é essa?")]
    [InlineData("Qual circuito é esse?")]
    [InlineData("Qual carro estou usando?")]
    public void Sessao(string text)
    {
        Assert.Equal(EngineerIntent.GetSessionInfo, IntentParser.Parse(text));
    }

    [Theory]
    [InlineData("Engenheiro, no próximo pit coloca 30 litros e não troca pneu")]
    [InlineData("Coloca 25 litros no próximo pit")]
    [InlineData("Não troca os pneus")]
    [InlineData("Troca só os pneus dianteiros")]
    [InlineData("Remove o abastecimento")]
    [InlineData("Ativa o reparo rápido")]
    [InlineData("Quando parar nos box quero adicionar 3 litros")]
    public void ComandosDeBox_NaoVmComoPergunta_ESimComoPedido(string text)
    {
        // nao sao pergunta operacional: quem trata e o CarCommandParser + dispatcher
        Assert.Equal(EngineerIntent.Unknown, IntentParser.Parse(text));
        Assert.True(CarCommandParser.TryParse(text, out _));
    }

    [Fact]
    public void PerguntaBoxMarcado_EhConsulta()
    {
        Assert.Equal(EngineerIntent.GetBoxStatus, IntentParser.Parse("O que está marcado no box?"));
    }

    [Theory]
    [InlineData("Liga o farol")]
    [InlineData("Desliga o limpador")]
    public void ControlesDoCarro_SemComandoNaSdk(string text)
    {
        Assert.Equal(EngineerIntent.VehicleControlUnsupported, IntentParser.Parse(text));
    }

    [Theory]
    [InlineData("Onde estou perdendo tempo?")]
    [InlineData("Bom dia")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void NaoEntendido(string? text)
    {
        Assert.Equal(EngineerIntent.Unknown, IntentParser.Parse(text));
    }

    [Fact]
    public void Normaliza_AcentosEPontuacao()
    {
        Assert.Equal("engenheiro quanto combustivel tenho", IntentParser.Normalize("Engenheiro, quanto COMBUSTÍVEL tenho?!"));
    }
}
