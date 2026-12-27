using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Config;

namespace iRacingAssist.Tests;

/// <summary>v2.8: campos da legenda (overlay) configuraveis por Configuracao e por voz.</summary>
public class OverlayFieldTests
{
    [Fact]
    public void ConjuntoDeCamposTemODefaultDeHoje()
    {
        var defaults = OverlayFieldSet.Parse(OverlayFieldSet.Default);
        Assert.Contains("plan", defaults);
        Assert.Contains("answer", defaults);
        Assert.Contains("fuel", defaults);
        Assert.Contains("lap", defaults);
        Assert.Contains("relatives", defaults);
        Assert.Contains("incidents", defaults);
        Assert.DoesNotContain("times", defaults);

        // configuracao antiga (sem a chave) cai no default
        Assert.Equal(defaults, OverlayFieldSet.Parse(null));
        Assert.Equal(OverlayFieldSet.Default, new AppConfig().OverlayFields);
        Assert.Equal(7, OverlayFieldSet.All.Count);
    }

    [Fact]
    public void NormalizaCsvIgnorandoDesconhecidosEMantendoOrdem()
    {
        Assert.Equal("plan,fuel", OverlayFieldSet.Normalize("fuel,plan"));
        Assert.Equal("times,incidents", OverlayFieldSet.Normalize("nao-existe,incidents,TIMES"));
        Assert.Equal("", OverlayFieldSet.Normalize(""));
        Assert.Equal(OverlayFieldSet.Default, OverlayFieldSet.Normalize(null));
        Assert.Equal(OverlayFieldSet.AllCsv, OverlayFieldSet.Normalize(string.Join(",", OverlayFieldSet.All.Reverse().Select(f => f.Id))));
    }

    [Fact]
    public void LigaEDesligaUmCampo()
    {
        Assert.Contains("times", OverlayFieldSet.Parse(OverlayFieldSet.Set(OverlayFieldSet.Default, "times", true)));
        Assert.DoesNotContain("incidents", OverlayFieldSet.Parse(OverlayFieldSet.Set(OverlayFieldSet.Default, "incidents", false)));
        Assert.Equal(OverlayFieldSet.Set(OverlayFieldSet.Default, "xpto", true), OverlayFieldSet.Normalize(OverlayFieldSet.Default));
        Assert.Equal("plan,answer", OverlayFieldSet.Compact);
        Assert.True(OverlayFieldSet.IsOn(OverlayFieldSet.Default, "fuel"));
        Assert.False(OverlayFieldSet.IsOn(OverlayFieldSet.Default, "times"));
    }

    [Theory]
    [InlineData("mostra combustível na legenda", OverlayFieldAction.Enable, "fuel")]
    [InlineData("quero o combustível no overlay", OverlayFieldAction.Enable, "fuel")]
    [InlineData("liga a autonomia na legenda", OverlayFieldAction.Enable, "fuel")]
    [InlineData("tira incidentes da legenda", OverlayFieldAction.Disable, "incidents")]
    [InlineData("legenda sem incidentes", OverlayFieldAction.Disable, "incidents")]
    [InlineData("esconde os relativos da legenda", OverlayFieldAction.Disable, "relatives")]
    [InlineData("mostra os relativos na legenda", OverlayFieldAction.Enable, "relatives")]
    [InlineData("mostra os tempos na legenda", OverlayFieldAction.Enable, "times")]
    [InlineData("mostra a melhor volta na legenda", OverlayFieldAction.Enable, "times")]
    [InlineData("liga o plano na legenda", OverlayFieldAction.Enable, "plan")]
    [InlineData("mostra a posição na legenda", OverlayFieldAction.Enable, "lap")]
    [InlineData("mostra a última resposta na legenda", OverlayFieldAction.Enable, "answer")]
    [InlineData("legenda completa", OverlayFieldAction.Complete, "")]
    [InlineData("legenda compacta", OverlayFieldAction.Compact, "")]
    [InlineData("legenda só o plano", OverlayFieldAction.Compact, "")]
    public void ComandosDeCampoDaLegenda(string text, OverlayFieldAction expected, string field)
    {
        var command = OverlayFieldCommandParser.Parse(text);
        Assert.Equal(expected, command.Action);
        Assert.Equal(field, command.FieldId);
    }

    [Theory]
    [InlineData("mostra a legenda")]
    [InlineData("esconde a legenda")]
    [InlineData("tira a legenda")]
    [InlineData("quanto combustível eu tenho?")]
    [InlineData("coloca 30 litros no box")]
    [InlineData("mostra a legenda no jogo")]
    [InlineData("")]
    public void FrasesQueNaoSaoDeCampoDaLegendaFicamParaOFluxoNormal(string text)
    {
        Assert.Equal(OverlayFieldAction.None, OverlayFieldCommandParser.Parse(text).Action);
    }
}
