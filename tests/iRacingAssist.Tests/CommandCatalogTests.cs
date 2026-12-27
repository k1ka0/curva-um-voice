using iRacingAssist.Core.Commands;

namespace iRacingAssist.Tests;

public class CommandCatalogTests
{
    [Fact]
    public void TodaPerguntaDoCatalogoEhEntendidaComoOIntentDocumentado()
    {
        foreach (var q in CommandCatalog.Questions)
        {
            Assert.Equal(q.Intent, IntentParser.Parse(q.Phrase));
        }
    }

    [Fact]
    public void TodoComandoDeBoxDoCatalogoEhInterpretadoComOMesmoTipo()
    {
        foreach (var b in CommandCatalog.BoxCommands)
        {
            Assert.True(CarCommandParser.TryParse(b.Phrase, out var request), $"não reconheci: {b.Phrase}");
            Assert.Equal(b.Kind, request.Kind.ToString());
        }
    }

    [Fact]
    public void TodoComandoDoSdkDoCatalogoEhInterpretadoComOMesmoTipo()
    {
        foreach (var s in CommandCatalog.SdkCommands)
        {
            Assert.True(CarCommandParser.TryParse(s.Phrase, out var request), $"não reconheci: {s.Phrase}");
            Assert.Equal(s.Kind, request.Kind.ToString());
        }
    }

    [Fact]
    public void TodoComandoDeChatDoCatalogoDisparaOMacroCorrespondente()
    {
        foreach (var c in CommandCatalog.Build().ChatCommands)
        {
            Assert.True(CarCommandParser.TryParse(c.Phrase, out var request), $"não reconheci: {c.Phrase}");
            Assert.Equal(CarRequestKind.ChatMacro, request.Kind);
            Assert.Equal(c.Kind, request.Chat.ToString());
        }
    }

    [Fact]
    public void NenhumIntentDePerguntaFicouDeForaDoCatalogo()
    {
        var mostrados = CommandCatalog.Questions.Select(q => q.Intent).ToHashSet();
        var fora = new[] { EngineerIntent.Unknown, EngineerIntent.CarCommand, EngineerIntent.ChatCommand, EngineerIntent.VehicleControlUnsupported };
        var esperados = Enum.GetValues<EngineerIntent>().Where(i => !fora.Contains(i)).ToHashSet();

        Assert.Empty(esperados.Except(mostrados));
        Assert.Empty(mostrados.Except(esperados));
    }

    [Fact]
    public void CatalogoMostraTextoDoAtalhoDeChatDoAppIni()
    {
        var macros = ChatMacroLibrary.FromIni("[Autochat Messages]\nAutoChatStr1=Pitting In$\nAutoChatStr2=Sorry about that$\n");
        var data = CommandCatalog.Build(macros);

        var pittingIn = data.ChatCommands.Single(c => c.Kind == nameof(ChatMacroKind.PittingIn));
        Assert.Contains("Pitting In", pittingIn.Description);

        var goodLuck = data.ChatCommands.Single(c => c.Kind == nameof(ChatMacroKind.GoodLuck));
        Assert.Contains("sem atalho configurado", goodLuck.Description);
    }

    [Fact]
    public void FiltroFuncionaPorTermoEmCadaGrupo()
    {
        var data = CommandCatalog.Build();
        Assert.Equal(data.Questions.Count, CommandCatalog.Filter(data.Questions, "").Count);
        Assert.Equal(data.Questions.Count, CommandCatalog.Filter(data.Questions, "   ").Count);

        Assert.Contains(CommandCatalog.Filter(data.Questions, "combustivel"), q => q.Intent == EngineerIntent.GetFuelLevel);
        Assert.DoesNotContain(CommandCatalog.Filter(data.Questions, "combustivel"), q => q.Intent == EngineerIntent.GetPosition);

        var pneus = CommandCatalog.Filter(data.BoxCommands, "pneu");
        Assert.True(pneus.Count >= 3);
        Assert.All(pneus, i => Assert.Contains("pneu", IntentParser.Normalize(i.Phrase + i.Description)));
    }

    [Fact]
    public void CatalogoTemItensEmTodosOsGruposEDicas()
    {
        var data = CommandCatalog.Build();
        Assert.True(data.Questions.Count >= 12);
        Assert.True(data.BoxCommands.Count >= 10);
        Assert.Equal(3, data.SdkCommands.Count);
        Assert.Equal(6, data.AppCommands.Count);
        Assert.Equal(3, data.VoiceCommands.Count);
        Assert.Equal(63, data.Questions.Count + data.BoxCommands.Count + data.SdkCommands.Count + data.AppCommands.Count + data.VoiceCommands.Count + data.CoachCommands.Count + data.ChatCommands.Count);
        Assert.Equal(10, data.ChatCommands.Count);
        Assert.True(data.Limitations.Count >= 3);
        Assert.All(data.Limitations, l => Assert.False(string.IsNullOrWhiteSpace(l)));
    }
}
