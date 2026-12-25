using iRacingAssist.Core.Commands;

namespace iRacingAssist.Tests;

public class ChatMacroLibraryTests
{
    private const string SampleIni = """
[Graphics]
AutoChatStr1=NaoEhSecaoCerta$

[Autochat Messages]
AutoChatStr1=Pitting In$                	; Auto chat message, use $ at the end to auto transmit
AutoChatStr10=Good Race!$               	; Auto chat message
AutoChatStr11=#lf rf lr rr ws fuel 500g$	; auto chat message
AutoChatStr2=Pitting Out$               	; Auto chat message,
AutoChatStr3=Pass Left$                 	; Auto chat message
AutoChatStr4=Pass Right$                	; Auto chat message
AutoChatStr5=Sorry!$                    	; Auto chat message
AutoChatStr6=Thanks!$                   	; Auto chat message
AutoChatStr7=You're welcome$            	; Auto chat message
AutoChatStr8=Ok$                        	; Auto chat message
AutoChatStr9=Good Luck!$                	; Auto chat message

[AutoLoadHUD]
global=Baseline
""";

    [Fact]
    public void LeOsQuinzeAtalhosDaSecaoCerta()
    {
        var lib = ChatMacroLibrary.FromIni(SampleIni);

        Assert.Equal(11, lib.Count);
        Assert.Equal("Pitting In", lib.TextOf(1));
        Assert.Equal("Pitting Out", lib.TextOf(2));
        Assert.Equal("Good Race!", lib.TextOf(10));
        Assert.Equal("#lf rf lr rr ws fuel 500g", lib.TextOf(11));
        Assert.Null(lib.TextOf(12));
    }

    [Theory]
    [InlineData(ChatMacroKind.PittingIn, 1)]
    [InlineData(ChatMacroKind.PittingOut, 2)]
    [InlineData(ChatMacroKind.PassLeft, 3)]
    [InlineData(ChatMacroKind.PassRight, 4)]
    [InlineData(ChatMacroKind.Sorry, 5)]
    [InlineData(ChatMacroKind.Thanks, 6)]
    [InlineData(ChatMacroKind.YoureWelcome, 7)]
    [InlineData(ChatMacroKind.Ok, 8)]
    [InlineData(ChatMacroKind.GoodLuck, 9)]
    [InlineData(ChatMacroKind.GoodRace, 10)]
    public void ResolveOSlotDeCadaFrase(ChatMacroKind kind, int slot)
    {
        Assert.Equal(slot, ChatMacroLibrary.FromIni(SampleIni).FindMacro(kind));
    }

    [Fact]
    public void AtalhoInexistente_RetornaNulo()
    {
        var lib = ChatMacroLibrary.FromIni("[Autochat Messages]\nAutoChatStr1=Pitting In$\n");

        Assert.Null(lib.FindMacro(ChatMacroKind.GoodRace));
    }

    [Fact]
    public void IniVazioOuLixo_NaoQuebra()
    {
        Assert.Equal(0, ChatMacroLibrary.FromIni("").Count);
        Assert.Equal(0, ChatMacroLibrary.FromIni("sem secao nenhuma").Count);
        Assert.Equal(0, ChatMacroLibrary.Load("C:/caminho/que/nao/existe/app.ini").Count);
    }

    [Fact]
    public void AppIniRealDestaMaquina_TemPittingIn()
    {
        var lib = ChatMacroLibrary.Load();
        if (!File.Exists(ChatMacroLibrary.DefaultAppIniPath)) return;

        Assert.True(lib.Count > 0);
        Assert.NotNull(lib.FindMacro(ChatMacroKind.PittingIn));
    }
}
