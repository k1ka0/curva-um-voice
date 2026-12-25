using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Engineer;

namespace iRacingAssist.Tests;

public class AnalysisSpeechTests
{
    private static LapRecord Lap(int number, double[] sectors, Func<int, double>? speed = null, Func<int, double>? brake = null)
    {
        var points = new LapPoint[101];
        for (var pct = 0; pct <= 100; pct++)
        {
            points[pct] = new LapPoint(pct, speed?.Invoke(pct) ?? 150, pct > 50 ? 0.95 : 0.2, brake?.Invoke(pct) ?? 0, 4, pct * 0.92);
        }

        return new LapRecord
        {
            LapNumber = number,
            LapTimeSec = sectors.Sum(),
            Valid = true,
            Points = points,
            SectorTimesSec = sectors,
            SectorStarts = new[] { 0.0, 0.3333, 0.6667 },
            TrackLengthKm = 4.309,
        };
    }

    [Theory]
    [InlineData("onde estou perdendo tempo", EngineerIntent.WhereLosingTime)]
    [InlineData("Onde eu perco tempo nessa pista?", EngineerIntent.WhereLosingTime)]
    [InlineData("qual meu ponto fraco", EngineerIntent.WhereLosingTime)]
    [InlineData("qual minha volta ideal", EngineerIntent.IdealLap)]
    [InlineData("qual minha melhor volta nesse circuito", EngineerIntent.GetBestLapHistory)]
    [InlineData("qual meu recorde aqui", EngineerIntent.GetBestLapHistory)]
    [InlineData("qual meu consumo médio com esse carro", EngineerIntent.GetFuelHistory)]
    [InlineData("qual meu consumo medio historico", EngineerIntent.GetFuelHistory)]
    public void FrasesViramAIntencaoCerta(string phrase, EngineerIntent expected)
    {
        Assert.Equal(expected, IntentParser.Parse(phrase));
    }

    [Fact]
    public void PerguntasAntigas_NaoForamEngolidas()
    {
        Assert.Equal(EngineerIntent.GetLapTimes, IntentParser.Parse("qual minha melhor volta"));
        Assert.Equal(EngineerIntent.GetFuelLevel, IntentParser.Parse("quanto combustível tenho"));
        Assert.Equal(EngineerIntent.GetAutonomy, IntentParser.Parse("quantas voltas consigo fazer"));
        Assert.Equal(EngineerIntent.GetLapTimes, IntentParser.Parse("qual foi minha ultima volta"));
    }

    [Fact]
    public void RespostaDeOndePerdeTempo_UsaASetorEPonto()
    {
        var best = Lap(1, new[] { 30.0, 30.0, 30.0 }, brake: pct => pct is >= 58 and <= 62 ? 0.5 : 0);
        var slower = Lap(2, new[] { 30.0, 30.5, 30.0 },
            speed: pct => pct == 60 ? 138 : 150,
            brake: pct => pct is >= 52 and <= 56 ? 0.5 : 0);
        var state = new RaceEngineerState { Laps = new[] { best, slower } };

        var answer = EngineerSpeech.Answer(EngineerIntent.WhereLosingTime, state);

        Assert.Contains("segundo setor", answer);
        Assert.Contains("60%", answer);
        Assert.Contains("metros antes", answer);
    }

    [Fact]
    public void SemDuasVoltasValidas_PedeParaRodar()
    {
        var state = new RaceEngineerState { Laps = new[] { Lap(1, new[] { 30.0, 30.0, 30.0 }) } };

        var answer = EngineerSpeech.Answer(EngineerIntent.WhereLosingTime, state);

        Assert.Contains("pelo menos duas voltas", answer);
    }

    [Fact]
    public void MelhorVoltaIgualAUltima_ComparaComAAnterior()
    {
        var a = Lap(1, new[] { 30.0, 30.4, 30.0 });
        var b = Lap(2, new[] { 30.0, 30.0, 30.0 });
        var state = new RaceEngineerState { Laps = new[] { a, b } };

        var answer = EngineerSpeech.Answer(EngineerIntent.WhereLosingTime, state);

        Assert.Contains("sua melhor", answer);
        Assert.Contains("volta anterior", answer);
    }

    [Fact]
    public void VoltaIdealRespondeComOsSetores()
    {
        var state = new RaceEngineerState
        {
            Laps = new[]
            {
                Lap(1, new[] { 29.5, 30.0, 30.0 }),
                Lap(2, new[] { 30.0, 29.0, 30.5 }),
            },
        };

        var answer = EngineerSpeech.Answer(EngineerIntent.IdealLap, state);

        Assert.Contains("volta ideal", answer);
        Assert.Contains("1:28.5", answer);
    }

    [Fact]
    public void HistoricoDeMelhorVoltaEConsumo()
    {
        var state = new RaceEngineerState
        {
            History = new LapHistorySummary
            {
                Laps = 14,
                BestLapSec = 88.321,
                BestLapAt = new DateTimeOffset(2026, 12, 20, 15, 0, 0, TimeSpan.FromHours(-3)),
                AverageFuelPerLap = 2.44,
                WorstSectorUsually = 2,
            },
            Laps = new[] { Lap(1, new[] { 30.0, 30.0, 30.0 }) },
        };

        var best = EngineerSpeech.Answer(EngineerIntent.GetBestLapHistory, state);
        var fuel = EngineerSpeech.Answer(EngineerIntent.GetFuelHistory, state);

        Assert.Contains("1:28.321", best);
        Assert.Contains("20/12", best);
        Assert.Contains("14 voltas", best);
        Assert.Contains("2,44", fuel);
        Assert.Contains("segundo setor", fuel);
    }

    [Fact]
    public void SemHistorico_RespostaHonesta()
    {
        var state = new RaceEngineerState();

        Assert.Contains("Ainda não tenho voltas guardadas", EngineerSpeech.Answer(EngineerIntent.GetBestLapHistory, state));
        Assert.Contains("Ainda não tenho consumo guardado", EngineerSpeech.Answer(EngineerIntent.GetFuelHistory, state));
        Assert.Contains("Ainda não tenho voltas válidas", EngineerSpeech.Answer(EngineerIntent.IdealLap, state));
    }
}
