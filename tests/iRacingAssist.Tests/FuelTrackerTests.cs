using iRacingAssist.Core.Strategy;

namespace iRacingAssist.Tests;

public class FuelTrackerTests
{
    [Fact]
    public void CalculaConsumoPorVolta_NoCruzamentoDaLinha()
    {
        var tracker = new FuelTracker();
        tracker.Observe(30.0, 1, false);
        tracker.Observe(27.6, 2, false);
        tracker.Observe(25.2, 3, false);

        Assert.Equal(2.4, tracker.MedianLitersPerLap!.Value, 3);
        Assert.Equal(2.4, tracker.AverageLitersPerLap!.Value, 3);
        Assert.Equal(2.4, tracker.MaxLitersPerLap!.Value, 3);
        Assert.Equal(2, tracker.Samples.Count);
    }

    [Fact]
    public void MesmoNumeroDeVolta_NaoDuplicaAmostra()
    {
        var tracker = new FuelTracker();
        tracker.Observe(30.0, 1, false);
        tracker.Observe(29.0, 1, false);
        tracker.Observe(28.0, 1, false);

        Assert.Empty(tracker.Samples);
    }

    [Fact]
    public void VoltaComReabastecimento_EhDescartada()
    {
        var tracker = new FuelTracker();
        tracker.Observe(30.0, 1, false);
        tracker.Observe(27.6, 2, false);   // 2,4 medida
        tracker.Observe(40.0, 2, false);   // reabasteceu no meio da volta
        tracker.Observe(37.6, 3, false);   // volta com pit: nao conta

        Assert.Single(tracker.Samples);
        Assert.Equal(2.4, tracker.Samples[0], 3);
    }

    [Fact]
    public void VoltaNaRuaDeBox_EhDescartada()
    {
        var tracker = new FuelTracker();
        tracker.Observe(30.0, 1, false);
        tracker.Observe(29.0, 1, true);
        tracker.Observe(27.6, 2, true);

        Assert.Empty(tracker.Samples);
    }

    [Fact]
    public void ConsumoIrrelevante_EhIgnorado()
    {
        var tracker = new FuelTracker();
        tracker.Observe(30.0, 1, false);
        tracker.Observe(29.99, 2, false);

        Assert.Empty(tracker.Samples);
    }

    [Fact]
    public void Janela_MantemApenasAsUltimasVoltas()
    {
        var tracker = new FuelTracker(window: 2);
        tracker.Observe(40.0, 1, false);
        tracker.Observe(37.0, 2, false);   // 3,0
        tracker.Observe(34.0, 3, false);   // 3,0
        tracker.Observe(31.8, 4, false);   // 2,2
        tracker.Observe(29.6, 5, false);   // 2,2

        Assert.Equal(2, tracker.Samples.Count);
        Assert.Equal(2.2, tracker.MedianLitersPerLap!.Value, 3);
    }

    [Fact]
    public void Mediana_ResisteAVoltaAtipica()
    {
        var tracker = new FuelTracker();
        tracker.Observe(40.0, 1, false);
        tracker.Observe(37.6, 2, false);   // 2,4
        tracker.Observe(35.2, 3, false);   // 2,4
        tracker.Observe(31.0, 4, false);   // 4,2 (bandeira amarela)
        tracker.Observe(28.6, 5, false);   // 2,4

        Assert.Equal(2.4, tracker.MedianLitersPerLap!.Value, 3);
        Assert.Equal(4.2, tracker.MaxLitersPerLap!.Value, 3);
        Assert.True(tracker.AverageLitersPerLap!.Value > 2.4);
    }

    [Fact]
    public void Reset_ZeraHistorico()
    {
        var tracker = new FuelTracker();
        tracker.Observe(30.0, 1, false);
        tracker.Observe(27.6, 2, false);
        tracker.Reset();

        Assert.Empty(tracker.Samples);
        Assert.Null(tracker.MedianLitersPerLap);
    }
}
