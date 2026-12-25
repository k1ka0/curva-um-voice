using System.Globalization;
using iRacingAssist.Core.Formatting;

namespace iRacingAssist.Core.Strategy;

public enum EconomyLevel
{
    None,
    Light,
    Medium,
    Strong,
    PitRequired,
}

public sealed record FuelEconomyPlan
{
    public EconomyLevel Level { get; init; } = EconomyLevel.None;
    public double? SavePercent { get; init; }
    public double? SaveLitersPerLap { get; init; }
    public string Advice { get; init; } = "";
}

/// <summary>
/// Quanto o piloto precisa economizar por volta para terminar a corrida sem parar.
/// Niveis: leve ate 3%, media ate 6%, forte ate 10%; acima de 10% o teto seguro e parar no box.
/// </summary>
public static class FuelEconomyPlanner
{
    public const double LightPercent = 3.0;
    public const double MediumPercent = 6.0;
    public const double StrongPercent = 10.0;

    private static readonly CultureInfo PtBr = RaceFormat.PtBr;

    public static FuelEconomyPlan Compute(FuelPlan plan)
    {
        if (plan.FuelLiters is not { } fuel || plan.EffectivePerLap is not > 0 || plan.LapsRemaining is not > 0)
        {
            return new FuelEconomyPlan
            {
                Level = EconomyLevel.None,
                Advice = "Ainda não tenho dados suficientes para calcular quanto economizar.",
            };
        }

        var perLap = plan.EffectivePerLap.Value;
        var needed = plan.LapsRemaining.Value * perLap;
        if (fuel >= needed)
        {
            return new FuelEconomyPlan
            {
                Level = EconomyLevel.None,
                SavePercent = 0,
                SaveLitersPerLap = 0,
                Advice = $"Não precisa economizar: o combustível dá para terminar com {RaceFormat.Liters(fuel - needed)} de sobra.",
            };
        }

        var savePercent = (1 - fuel / needed) * 100;
        var savePerLap = perLap * savePercent / 100;
        var level = savePercent switch
        {
            <= LightPercent => EconomyLevel.Light,
            <= MediumPercent => EconomyLevel.Medium,
            <= StrongPercent => EconomyLevel.Strong,
            _ => EconomyLevel.PitRequired,
        };

        var numbers = $"{savePercent.ToString("0.0", PtBr)}% por volta, cerca de {RaceFormat.Liters(savePerLap, "0.00")} por volta";
        var advice = level switch
        {
            EconomyLevel.Light => $"Para terminar sem parar, economize {numbers}. Alivie um pouco o acelerador na saída das curvas.",
            EconomyLevel.Medium => $"Para terminar sem parar, economize {numbers}. Solte o acelerador mais cedo, freie menos e mantenha o giro baixo nas retas.",
            EconomyLevel.Strong => $"Economia forte: {numbers}. Reduza a velocidade máxima nas retas, evite freadas fortes e use marchas mais altas.",
            _ => $"Seria preciso economizar {numbers}, acima do teto seguro de 10%. É melhor planejar uma parada no box.",
        };

        return new FuelEconomyPlan
        {
            Level = level,
            SavePercent = savePercent,
            SaveLitersPerLap = savePerLap,
            Advice = advice,
        };
    }
}
