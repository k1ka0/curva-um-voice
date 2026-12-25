using iRacingAssist.Core.Strategy;

namespace iRacingAssist.Tests;

public class FuelMemoryTests
{
    private static string TempFile() =>
        Path.Combine(Path.GetTempPath(), $"iracingassist-mem-{Guid.NewGuid():N}.json");

    [Fact]
    public void GuardaEPreservaOsValores()
    {
        var path = TempFile();
        try
        {
            var store = new FuelMemoryStore(path);
            store.AddSample("ferrari@interlagos", 2.4);
            store.AddSample("ferrari@interlagos", 2.6);
            store.Save();

            var reloaded = new FuelMemoryStore(path);

            Assert.Equal(2, reloaded.Count("ferrari@interlagos"));
            Assert.Equal(2.5, reloaded.AveragePerLap("ferrari@interlagos")!.Value, 3);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MediaAparada_DescartaExtremos()
    {
        var store = new FuelMemoryStore(TempFile());
        foreach (var v in new[] { 2.0, 2.4, 2.4, 2.5, 2.4, 2.4, 2.5, 2.4, 2.4, 8.0 }) store.AddSample("k", v);

        var avg = store.AveragePerLap("k")!.Value;

        Assert.InRange(avg, 2.35, 2.55);   // sem o 8.0 e sem o 2.0 da ponta
    }

    [Fact]
    public void MenosDeDuasAmostras_NaoEstima()
    {
        var store = new FuelMemoryStore(TempFile());
        store.AddSample("k", 2.4);

        Assert.Null(store.AveragePerLap("k"));
        Assert.Equal(1, store.Count("k"));
    }

    [Fact]
    public void ValoresForaDaFaixa_SaoIgnorados()
    {
        var store = new FuelMemoryStore(TempFile());
        store.AddSample("k", 0.01);
        store.AddSample("k", 99);

        Assert.Equal(0, store.Count("k"));
    }

    [Fact]
    public void ChaveCarroPista_Normalizada()
    {
        Assert.Equal("ferrari 488@interlagos", FuelMemoryStore.KeyFor(" Ferrari 488 ", "INTERLAGOS"));
        Assert.Equal("", FuelMemoryStore.KeyFor("", "Interlagos"));
        Assert.Equal("", FuelMemoryStore.KeyFor("Ferrari", null));
    }

    [Fact]
    public void Janela_MaximoDe20Amostras()
    {
        var store = new FuelMemoryStore(TempFile());
        for (var i = 0; i < 30; i++) store.AddSample("k", 2.4);

        Assert.Equal(FuelMemoryStore.MaxSamples, store.Count("k"));
    }
}
