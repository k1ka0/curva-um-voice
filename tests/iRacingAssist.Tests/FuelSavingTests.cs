using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Strategy;

namespace iRacingAssist.Tests;

public class FuelSavingTests
{
    private static RaceEngineerState State(FuelPlan plan) => new() { Fuel = plan };

    [Fact]
    public void CombustivelDeSobra_FicaNoNivelNenhum()
    {
        var plan = new FuelPlan { FuelLiters = 100, EffectivePerLap = 1, LapsRemaining = 20 };

        Assert.Equal(EconomyLevel.None, FuelEconomyPlanner.Compute(plan).Level);
    }

    [Theory]
    [InlineData(19.5, 20, EconomyLevel.Light)]      // economizar 2,5%
    [InlineData(19.0, 20, EconomyLevel.Medium)]     // 5%
    [InlineData(18.0, 20, EconomyLevel.Strong)]     // 10%
    [InlineData(16.0, 20, EconomyLevel.PitRequired)] // 20%
    public void FaixasDeEconomia(double fuelFor20Laps, double needed, EconomyLevel expected)
    {
        var plan = new FuelPlan { FuelLiters = fuelFor20Laps, EffectivePerLap = 1.0, LapsRemaining = (int)needed };

        var result = FuelEconomyPlanner.Compute(plan);

        Assert.Equal(expected, result.Level);
        Assert.NotNull(result.SavePercent);
        Assert.True(result.SavePercent > 0);
    }

    [Fact]
    public void SemEconomiaQuandoSobraCombustivel()
    {
        var plan = new FuelPlan { FuelLiters = 30, EffectivePerLap = 2.4, LapsRemaining = 10 };

        var result = FuelEconomyPlanner.Compute(plan);

        Assert.Equal(EconomyLevel.None, result.Level);
        Assert.Contains("Não precisa economizar", result.Advice);
    }

    [Fact]
    public void TextoDizPercentualELitrosPorVolta()
    {
        var plan = new FuelPlan { FuelLiters = 19.0, EffectivePerLap = 1.0, LapsRemaining = 20 };

        var result = FuelEconomyPlanner.Compute(plan);

        Assert.Contains("5,0%", result.Advice);
        Assert.Contains("0,05", result.Advice);
        Assert.Equal(0.05, result.SaveLitersPerLap!.Value, 3);
    }

    [Fact]
    public void AcimaDoTetoDezPorCento_RecomendaParar()
    {
        var plan = new FuelPlan { FuelLiters = 17.0, EffectivePerLap = 1.0, LapsRemaining = 20 };

        var result = FuelEconomyPlanner.Compute(plan);

        Assert.Equal(EconomyLevel.PitRequired, result.Level);
        Assert.Contains("parada no box", result.Advice);
    }

    [Fact]
    public void SemDados_PedeParaEsperar()
    {
        var result = FuelEconomyPlanner.Compute(new FuelPlan());

        Assert.Equal(EconomyLevel.None, result.Level);
        Assert.Contains("Ainda não tenho dados", result.Advice);
    }

    [Fact]
    public void FalaViraIntencaoDeEconomia()
    {
        Assert.Equal(EngineerIntent.FuelSaving, IntentParser.Parse("Quanto preciso economizar?"));
        Assert.Equal(EngineerIntent.FuelSaving, IntentParser.Parse("como economizar combustível"));
        Assert.Equal(EngineerIntent.FuelSaving, IntentParser.Parse("quanto economizar"));
    }

    [Fact]
    public void RespostaFalaUsaOPlano()
    {
        var state = State(new FuelPlan { FuelLiters = 19.0, EffectivePerLap = 1.0, LapsRemaining = 20 });

        var answer = EngineerSpeech.Answer(EngineerIntent.FuelSaving, state);

        Assert.Contains("5,0%", answer);
    }
}
