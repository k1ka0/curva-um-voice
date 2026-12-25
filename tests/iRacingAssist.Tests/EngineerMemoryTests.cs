using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Strategy;

namespace iRacingAssist.Tests;

public class EngineerMemoryTests
{
    private static string TempFile() =>
        Path.Combine(Path.GetTempPath(), $"iracingassist-eng-{Guid.NewGuid():N}.json");

    [Fact]
    public void VoltasLimpas_AlimentamAMemoriaDoCarroPista()
    {
        var path = TempFile();
        try
        {
            var memory = new FuelMemoryStore(path);
            var engineer = new RaceEngineerService(marginLaps: 0.5, memory: memory);

            engineer.Process(TestData.Race(fuel: 30.0, lap: 1));
            engineer.Process(TestData.Race(fuel: 27.6, lap: 2));
            engineer.Process(TestData.Race(fuel: 25.2, lap: 3));

            var key = FuelMemoryStore.KeyFor("Ferrari 488 GT3 Evo 2020", "Autódromo José Carlos Pace");
            Assert.Equal(2, memory.Count(key));
            Assert.Equal(2.4, memory.AveragePerLap(key)!.Value, 3);
            Assert.Equal(FuelBasis.Measured, engineer.State.Fuel.Basis);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SessaoNova_UsaMemoriaJaNaPrimeiraVolta()
    {
        var path = TempFile();
        try
        {
            var memory = new FuelMemoryStore(path);
            for (var i = 0; i < 4; i++) memory.AddSample(FuelMemoryStore.KeyFor("Ferrari 488 GT3 Evo 2020", "Autódromo José Carlos Pace"), 2.4);
            memory.Save();

            var engineer = new RaceEngineerService(marginLaps: 0.5, memory: new FuelMemoryStore(path));
            var state = engineer.Process(TestData.Race(fuel: 28.0, lap: 1, lapsRemain: 12));

            Assert.Equal(FuelBasis.Memory, state.Fuel.Basis);
            Assert.Equal(2.4, state.Fuel.EffectivePerLap!.Value, 2);
            Assert.Equal(4, state.Fuel.MemorySamples);
            // 12.5 * 2.4 = 30 L > 28 L
            Assert.Equal(30.0, state.Fuel.FuelNeededLiters!.Value, 1);
            Assert.Equal(FuelVerdict.NotEnough, state.Fuel.Verdict);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TrocaDeCarroOuPista_RecomecaOConsumoMedido()
    {
        var memory = new FuelMemoryStore(TempFile());
        var engineer = new RaceEngineerService(marginLaps: 0.5, memory: memory);

        engineer.Process(TestData.Race(fuel: 30.0, lap: 1));
        engineer.Process(TestData.Race(fuel: 27.6, lap: 2));
        Assert.Equal(1, engineer.State.Fuel.Samples);

        var otherTrack = engineer.Process(TestData.Race(fuel: 30.0, lap: 1, lapsRemain: 9) with { TrackName = "Outra Pista" });

        Assert.Equal(0, otherTrack.Fuel.Samples);
        Assert.Equal(FuelBasis.None, otherTrack.Fuel.Basis);
    }
}
