using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Tests;

public class FuelPlanCalculatorTests
{
    private static (TelemetrySnapshot Snapshot, FuelTracker Tracker) Build(double fuel, int lapsRemain, double perLap = 2.4, int samples = 2, SessionKind kind = SessionKind.Race)
    {
        var tracker = new FuelTracker();
        tracker.Observe(fuel + perLap * samples, 1, false);
        for (var i = 1; i <= samples; i++)
        {
            tracker.Observe(fuel + perLap * (samples - i), 1 + i, false);
        }

        var snapshot = TestData.Race(fuel: fuel, lap: 1 + samples, lapsRemain: lapsRemain, kind: kind);
        return (snapshot, tracker);
    }

    [Fact]
    public void CombustivelInsuficiente()
    {
        var (snapshot, tracker) = Build(fuel: 18.5, lapsRemain: 9);

        var plan = FuelPlanCalculator.Compute(snapshot, tracker, marginLaps: 0.5);

        Assert.Equal(2.4, plan.MedianPerLap!.Value, 3);
        Assert.Equal(7, plan.AutonomyLaps!.Value);          // floor(18.5 / 2.4)
        Assert.Equal(9, plan.LapsRemaining!.Value);
        Assert.Equal(22.8, plan.FuelNeededLiters!.Value, 2); // (9 + 0.5) * 2.4
        Assert.Equal(4.3, plan.FuelShortfallLiters!.Value, 2);
        Assert.Equal(FuelVerdict.NotEnough, plan.Verdict);
    }

    [Fact]
    public void CombustivelSuficienteComMargem()
    {
        var (snapshot, tracker) = Build(fuel: 30.0, lapsRemain: 9);

        var plan = FuelPlanCalculator.Compute(snapshot, tracker, marginLaps: 0.5);

        Assert.Equal(FuelVerdict.Enough, plan.Verdict);
        Assert.Null(plan.FuelShortfallLiters);
    }

    [Fact]
    public void CombustivelNoLimite_SemMargem()
    {
        var (snapshot, tracker) = Build(fuel: 21.7, lapsRemain: 9);

        var plan = FuelPlanCalculator.Compute(snapshot, tracker, marginLaps: 0.5);

        Assert.Equal(FuelVerdict.Marginal, plan.Verdict);
    }

    [Fact]
    public void SemVoltasMedidas_VereditoDesconhecido()
    {
        var tracker = new FuelTracker();
        var snapshot = TestData.Race(fuel: 18.5, lapsRemain: 9);

        var plan = FuelPlanCalculator.Compute(snapshot, tracker, marginLaps: 0.5);

        Assert.Empty(tracker.Samples);
        Assert.Null(plan.AutonomyLaps);
        Assert.Equal(FuelVerdict.Unknown, plan.Verdict);
        Assert.Equal(0, plan.Samples);
    }

    [Fact]
    public void SemCombustivelLeitura_VereditoDesconhecido()
    {
        var (snapshot, tracker) = Build(fuel: 18.5, lapsRemain: 9);
        var withoutFuel = snapshot with { FuelLiters = null };

        var plan = FuelPlanCalculator.Compute(withoutFuel, tracker, marginLaps: 0.5);

        Assert.Null(plan.FuelLiters);
        Assert.Equal(FuelVerdict.Unknown, plan.Verdict);
    }

    [Fact]
    public void CorridaPorTempo_ConverteTempoRestanteEmVoltas()
    {
        var (snapshot, tracker) = Build(fuel: 18.5, lapsRemain: 0);
        var timed = snapshot with { SessionLapsRemain = null, SessionLapsTotal = 0, SessionTimeRemainSec = 300, LapBestSec = 90 };

        var plan = FuelPlanCalculator.Compute(timed, tracker, marginLaps: 0.5);

        Assert.Equal(4, plan.LapsRemaining!.Value);   // ceil(300 / 90)
    }

    [Fact]
    public void Treino_SemAlvoDeVoltas_NaoDaVeredito()
    {
        var (snapshot, tracker) = Build(fuel: 18.5, lapsRemain: 0, kind: SessionKind.Practice);
        var practice = snapshot with { SessionLapsRemain = null, LapBestSec = 90, SessionLapsTotal = 0 };

        var plan = FuelPlanCalculator.Compute(practice, tracker, marginLaps: 0.5);

        Assert.Null(plan.LapsRemaining);
        Assert.Equal(7, plan.AutonomyLaps!.Value);
        Assert.Equal(FuelVerdict.Unknown, plan.Verdict);
    }

    [Fact]
    public void SemSessionLapsRemain_UsaTotalMenosVolta()
    {
        var tracker = new FuelTracker();
        tracker.Observe(30.0, 3, false);
        tracker.Observe(27.6, 4, false);
        var snapshot = TestData.Race(fuel: 27.6, lap: 4, lapsRemain: null, lapsTotal: 12);

        var plan = FuelPlanCalculator.Compute(snapshot, tracker, marginLaps: 0.5);

        Assert.Equal(9, plan.LapsRemaining!.Value);   // 12 - 4 + 1
    }

    [Fact]
    public void MargemMaior_AumentaNecessidade()
    {
        var (snapshot, tracker) = Build(fuel: 30.0, lapsRemain: 9);

        var semMargem = FuelPlanCalculator.Compute(snapshot, tracker, marginLaps: 0);
        var comMargem = FuelPlanCalculator.Compute(snapshot, tracker, marginLaps: 1.0);

        Assert.Equal(21.6, semMargem.FuelNeededLiters!.Value, 2);
        Assert.Equal(24.0, comMargem.FuelNeededLiters!.Value, 2);
    }

    [Fact]
    public void MemoriaDoCarroPista_UsadaQuandoaindaNaoHaConsumoMedido()
    {
        var tracker = new FuelTracker();
        var snapshot = TestData.Race(fuel: 18.5, lap: 1, lapsRemain: 9);

        var plan = FuelPlanCalculator.Compute(snapshot, tracker, marginLaps: 0.5, memoryPerLap: 2.4, memorySamples: 8);

        Assert.Equal(FuelBasis.Memory, plan.Basis);
        Assert.Equal(2.4, plan.EffectivePerLap!.Value, 3);
        Assert.Equal(8, plan.MemorySamples);
        Assert.Equal(7, plan.AutonomyLaps!.Value);
        Assert.Equal(FuelVerdict.NotEnough, plan.Verdict);
    }

    [Fact]
    public void ConsumoInstantaneo_TemPrioridadeSobreMemoria()
    {
        var tracker = new FuelTracker();
        // 2,4 L por volta de 93 s -> 92,9 L/h
        var snapshot = TestData.Race(fuel: 18.5, lap: 1, lapsRemain: 9) with { FuelUsePerHour = 2.4 / 93.0 * 3600.0, LapBestSec = 93.0 };

        var plan = FuelPlanCalculator.Compute(snapshot, tracker, marginLaps: 0.5, memoryPerLap: 3.0);

        Assert.Equal(FuelBasis.InstantRate, plan.Basis);
        Assert.Equal(2.4, plan.EffectivePerLap!.Value, 2);
        Assert.Equal(FuelVerdict.NotEnough, plan.Verdict);
    }

    [Fact]
    public void ConsumoMedido_TemPrioridadeSobreInstantaneoEMemoria()
    {
        var (snapshot, tracker) = Build(fuel: 18.5, lapsRemain: 9);
        var withInstant = snapshot with { FuelUsePerHour = 200, LapBestSec = 93 };

        var plan = FuelPlanCalculator.Compute(withInstant, tracker, marginLaps: 0.5, memoryPerLap: 4.0);

        Assert.Equal(FuelBasis.Measured, plan.Basis);
        Assert.Equal(2.4, plan.EffectivePerLap!.Value, 3);
    }

    [Fact]
    public void SemNenhumaFonte_ContinuaDesconhecido()
    {
        var plan = FuelPlanCalculator.Compute(TestData.Race(), new FuelTracker(), marginLaps: 0.5);

        Assert.Equal(FuelBasis.None, plan.Basis);
        Assert.Null(plan.EffectivePerLap);
        Assert.Equal(FuelVerdict.Unknown, plan.Verdict);
    }

    [Fact]
    public void SessionLapsRemainEx_32767SignificaSemLimite()
    {
        var tracker = new FuelTracker();
        tracker.Observe(30.0, 1, false);
        tracker.Observe(27.6, 2, false);
        var unlimited = TestData.Race(fuel: 27.6, lap: 2, lapsRemain: null, lapsTotal: 0) with { SessionLapsRemainEx = 32767, SessionTimeRemainSec = -1 };

        var plan = FuelPlanCalculator.Compute(unlimited, tracker, marginLaps: 0.5);

        Assert.Null(plan.LapsRemaining);
        Assert.Equal(FuelVerdict.Unknown, plan.Verdict);
    }
}
