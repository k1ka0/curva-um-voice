using iRacingAssist.Core.Config;
using iRacingAssist.Desktop;

namespace iRacingAssist.Tests;

/// <summary>v2.7: posicao configuravel da legenda (presets, personalizada e monitores).</summary>
public class OverlayPlacementTests
{
    [Fact]
    public void PresetsCobremOsCantosECentroEPersonalizada()
    {
        Assert.Equal(9, OverlayLayout.Presets.Count);
        Assert.Equal(9, OverlayLayout.Presets.Select(p => p.Id).Distinct().Count());
        Assert.Equal("BottomCenter", OverlayLayout.Default);
        Assert.Equal("Inferior centro", OverlayLayout.LabelOf(null));
        Assert.Equal(0, OverlayLayout.IndexOf("nao-existe"));
        Assert.Equal("TopRight", OverlayLayout.Normalize("topright"));
        Assert.Equal("MiddleLeft", OverlayLayout.Normalize("MiddleLeft"));
        Assert.Contains(OverlayLayout.Presets, p => p.Id == "Custom" && p.Label.StartsWith("Personalizada"));
    }

    [Theory]
    [InlineData("BottomCenter", 660, 894)]
    [InlineData("BottomLeft", 32, 894)]
    [InlineData("BottomRight", 1288, 894)]
    [InlineData("TopCenter", 660, 48)]
    [InlineData("TopLeft", 32, 48)]
    [InlineData("TopRight", 1288, 48)]
    [InlineData("MiddleLeft", 32, 495)]
    [InlineData("MiddleRight", 1288, 495)]
    public void PresetsPosicionamNaAreaDeTrabalho(string preset, double left, double top)
    {
        // tela 1920x1080 (area de trabalho), overlay 600x90
        var (l, t) = OverlayLayout.Place(preset, 0, 0, 1920, 1080, 600, 90);
        Assert.Equal(left, l);
        Assert.Equal(top, t);
    }

    [Fact]
    public void PresetEmOutroMonitorUsaOOffsetDaArea()
    {
        // segundo monitor comecando em X=1920, area 1920x1040 (barra de tarefas embaixo)
        var (l, t) = OverlayLayout.Place("BottomCenter", 1920, 0, 1920, 1040, 600, 90);
        Assert.Equal(1920 + 660, l);
        Assert.Equal(1040 - 90 - 96, t);
    }

    [Fact]
    public void PersonalizadaUsaAsCoordenadasEGuardaDentroDaArea()
    {
        // tela virtual com dois monitores: x de -1920 a 1920, y de 0 a 1080
        var (l1, t1) = OverlayLayout.Place("Custom", -1920, 0, 3840, 1080, 600, 90, customX: -500, customY: 100);
        Assert.Equal(-500, l1);
        Assert.Equal(100, t1);

        var (l2, t2) = OverlayLayout.Place("Custom", -1920, 0, 3840, 1080, 600, 90, customX: 9000, customY: 9000);
        Assert.Equal(-1920 + 3840 - 600, l2);
        Assert.Equal(1080 - 90, t2);
    }

    [Fact]
    public void LegendaMaiorQueATelaFicaNaOrigem()
    {
        var (l, t) = OverlayLayout.Place("BottomCenter", 100, 50, 500, 40, 600, 90);
        Assert.Equal(100, l);
        Assert.Equal(50, t);
    }

    [Fact]
    public void MonitoresDoWindowsTemAreaValida()
    {
        var monitors = Monitors.All();
        Assert.NotEmpty(monitors);
        Assert.True(monitors[0].IsPrimary);
        foreach (var m in monitors)
        {
            Assert.True(m.Width > 0 && m.Height > 0);
            Assert.True(m.WorkWidth > 0 && m.WorkWidth <= m.Width);
            Assert.True(m.WorkHeight > 0 && m.WorkHeight <= m.Height);
            Assert.False(string.IsNullOrWhiteSpace(m.Label));
        }
    }

    [Fact]
    public void ConfiguracaoPadraoDa_legendaFicaNoInferiorCentroDaTelaPrincipal()
    {
        var cfg = new AppConfig();
        Assert.Equal("BottomCenter", cfg.OverlayPosition);
        Assert.Equal(0, cfg.OverlayScreen);
        Assert.Equal(0, cfg.OverlayX);
        Assert.Equal(0, cfg.OverlayY);
    }
}
