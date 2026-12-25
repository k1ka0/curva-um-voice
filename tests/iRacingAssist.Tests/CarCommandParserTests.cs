using iRacingAssist.Core.Commands;

namespace iRacingAssist.Tests;

public class CarCommandParserTests
{
    [Theory]
    [InlineData("Coloca 25 litros no próximo pit", 25)]
    [InlineData("Bota 30 litros de gasolina", 30)]
    [InlineData("Põe 12 litros no box", 12)]
    [InlineData("Adiciona 5 litros", 5)]
    [InlineData("Abastece 40 litros", 40)]
    [InlineData("40 litros no próximo pit", 40)]
    public void CombustivelComQuantidade(string text, int liters)
    {
        Assert.True(CarCommandParser.TryParse(text, out var request));
        Assert.Equal(CarRequestKind.FuelExact, request.Kind);
        Assert.Equal(liters, request.Liters);
    }

    [Theory]
    [InlineData("Abastece até o fim")]
    [InlineData("Coloca o necessário para terminar")]
    [InlineData("Combustível até o fim")]
    public void CombustivelAteOFim(string text)
    {
        Assert.True(CarCommandParser.TryParse(text, out var request));
        Assert.Equal(CarRequestKind.FuelToFinish, request.Kind);
    }

    [Theory]
    [InlineData("Tanque cheio")]
    [InlineData("Enche o tanque")]
    public void TanqueCheio(string text)
    {
        Assert.True(CarCommandParser.TryParse(text, out var request));
        Assert.Equal(CarRequestKind.FillTank, request.Kind);
    }

    [Theory]
    [InlineData("Tira o abastecimento")]
    [InlineData("Cancela o abastecimento")]
    [InlineData("Remove o abastecimento")]
    [InlineData("Sem combustível")]
    public void CancelaAbastecimento(string text)
    {
        Assert.True(CarCommandParser.TryParse(text, out var request));
        Assert.Equal(CarRequestKind.ClearFuel, request.Kind);
    }

    [Theory]
    [InlineData("Troca os 4 pneus", TireSet.All)]
    [InlineData("Troca os pneus", TireSet.All)]
    [InlineData("Troca só os pneus dianteiros", TireSet.Front)]
    [InlineData("Troca os traseiros", TireSet.Rear)]
    [InlineData("Troca o dianteiro esquerdo", TireSet.LeftFront)]
    [InlineData("Troca o dianteiro direito", TireSet.RightFront)]
    [InlineData("Troca o traseiro esquerdo", TireSet.LeftRear)]
    [InlineData("Troca o traseiro direito", TireSet.RightRear)]
    [InlineData("Pneus do lado esquerdo", TireSet.Left)]
    [InlineData("Pneus do lado direito", TireSet.Right)]
    public void TrocaDePneus(string text, TireSet tires)
    {
        Assert.True(CarCommandParser.TryParse(text, out var request));
        Assert.Equal(CarRequestKind.Tires, request.Kind);
        Assert.Equal(tires, request.Tires);
    }

    [Theory]
    [InlineData("Não troca os pneus")]
    [InlineData("Cancela os pneus")]
    [InlineData("Tira a troca de pneu")]
    [InlineData("Não troca pneu")]
    public void CancelaTrocaDePneus(string text)
    {
        Assert.True(CarCommandParser.TryParse(text, out var request));
        Assert.Equal(CarRequestKind.ClearTires, request.Kind);
    }

    [Theory]
    [InlineData("Pneu de chuva", 1)]
    [InlineData("Coloca o composto de chuva", 1)]
    [InlineData("Pneu seco", 0)]
    [InlineData("Coloca slick", 0)]
    public void CompostoDePneu(string text, int compound)
    {
        Assert.True(CarCommandParser.TryParse(text, out var request));
        Assert.Equal(CarRequestKind.TireCompound, request.Kind);
        Assert.Equal(compound, request.CompoundIndex);
    }

    [Theory]
    [InlineData("Ativa o reparo rápido", CarRequestKind.FastRepairOn)]
    [InlineData("Marca o fast repair", CarRequestKind.FastRepairOn)]
    [InlineData("Tira o reparo rápido", CarRequestKind.FastRepairOff)]
    [InlineData("Desmarca o reparo rápido", CarRequestKind.FastRepairOff)]
    public void ReparoRapido(string text, CarRequestKind kind)
    {
        Assert.True(CarCommandParser.TryParse(text, out var request));
        Assert.Equal(kind, request.Kind);
    }

    [Theory]
    [InlineData("Limpa o para-brisa", CarRequestKind.WindshieldOn)]
    [InlineData("Ativa o tear off", CarRequestKind.WindshieldOn)]
    [InlineData("Tira a limpeza do para-brisa", CarRequestKind.WindshieldOff)]
    public void ParaBrisa(string text, CarRequestKind kind)
    {
        Assert.True(CarCommandParser.TryParse(text, out var request));
        Assert.Equal(kind, request.Kind);
    }

    [Theory]
    [InlineData("Limpa tudo", CarRequestKind.ClearAll)]
    [InlineData("Desmarca tudo", CarRequestKind.ClearAll)]
    [InlineData("Limpa o box", CarRequestKind.ClearAll)]
    public void LimpaTudo(string text, CarRequestKind kind)
    {
        Assert.True(CarCommandParser.TryParse(text, out var request));
        Assert.Equal(kind, request.Kind);
    }

    [Theory]
    [InlineData("Avisa que vou entrar no pit", ChatMacroKind.PittingIn)]
    [InlineData("Vou sair do box", ChatMacroKind.PittingOut)]
    [InlineData("Passa pela esquerda", ChatMacroKind.PassLeft)]
    [InlineData("Passa pela direita", ChatMacroKind.PassRight)]
    [InlineData("Desculpa", ChatMacroKind.Sorry)]
    [InlineData("Foi mal", ChatMacroKind.Sorry)]
    [InlineData("Valeu", ChatMacroKind.Thanks)]
    [InlineData("De nada", ChatMacroKind.YoureWelcome)]
    [InlineData("Boa sorte", ChatMacroKind.GoodLuck)]
    [InlineData("Boa corrida", ChatMacroKind.GoodRace)]
    [InlineData("Manda ok", ChatMacroKind.Ok)]
    public void ChatMacros(string text, ChatMacroKind kind)
    {
        Assert.True(CarCommandParser.TryParse(text, out var request));
        Assert.Equal(CarRequestKind.ChatMacro, request.Kind);
        Assert.Equal(kind, request.Chat);
    }

    [Theory]
    [InlineData("Onde estou perdendo tempo?")]
    [InlineData("Qual minha melhor volta?")]
    [InlineData("Quanto combustível tenho?")]
    [InlineData("bom dia")]
    [InlineData("")]
    public void NaoEhComandoDeBox(string text)
    {
        Assert.False(CarCommandParser.TryParse(text, out _));
    }
}
