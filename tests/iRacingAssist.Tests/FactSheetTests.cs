using iRacingAssist.AI;
using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Race;
using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Tests;

/// <summary>v2.3: resumo deterministico (FactSheet), resposta livre da IA validada por numeros e contrato do prompt.</summary>
public class FactSheetTests
{
    private static CornerStat Corner(int index, double apexPct, double brakeM, double apexKmh, double exitKmh, double timeSec) =>
        new()
        {
            Index = index, ApexPct = apexPct, HasBraking = true, BrakeStartMeters = brakeM, BrakeTimeSec = 1.0, MaxBrake = 0.9,
            BrakeStartSpeedKmh = 200, EntrySpeedKmh = 150, ApexSpeedKmh = apexKmh, ExitSpeedKmh = exitKmh,
            ThrottlePickupMeters = 30, TimeSec = timeSec,
        };

    private static RaceEngineerState State()
    {
        var snap = TestData.Race(lap: 12, lapsRemain: 28, lapsTotal: 40) with
        {
            Mode = SourceMode.Demo,
            TrackName = "Interlagos",
            CarName = "Ferrari 488 GT3",
            SessionKind = SessionKind.Race,
            Position = 3,
            TotalCars = 6,
            FuelLiters = 18.5,
            FuelTankMaxLiters = 46,
            FuelUsePerHour = 96,
            TrackWetness = 4,
            Precipitation = 0.6,
            AirTempC = 21,
            TrackTempC = 26,
            IncidentCount = 4,
            IncidentLimit = 17,
            PitSvcFlags = PitServiceFlags.Fuel | PitServiceFlags.LeftFront,
            PitSvcFuelLiters = 30,
            LapBestSec = 93.2,
            LapLastSec = 93.4,
            TrackLengthKm = 4.0,
            PlayerCarIdx = 0,
            CarIdxLapDistPct = new[] { 0.50, 0.52, 0.45 },
            CarIdxLastLapTime = new[] { 93.2, 92.9, 93.5 },
            CarIdxPosition = new[] { 3, 2, 4 },
            CarIdxClassPosition = new[] { 3, 2, 4 },
            CarIdxTrackSurface = new[] { 3, 3, 3 },
            CarIdxOnPitRoad = new bool[3],
            CarIdxF2Time = new[] { 3.0, 2.4, 4.2 },
            CarIdxDriverName = new[] { "Você", "João Silva", "Marcos Lima" },
            CarIdxCarNumber = new[] { "01", "12", "7" },
            CarIdxClassId = new[] { 1, 1, 1 },
            PlayerClassId = 1,
        };
        var fuel = new FuelPlan
        {
            FuelLiters = 18.5,
            EffectivePerLap = 2.4,
            AutonomyLaps = 7.3,
            LapsRemaining = 28,
            MarginLaps = 0.5,
            FuelNeededLiters = 67.0,
            FuelShortfallLiters = 0.5,   // 18,5 + 46 = 64,5 < 67 -> falta 2,5
            EstimatedLapSec = 93.0,
            Basis = FuelBasis.Measured,
        };
        var best = new LapRecord
        {
            LapNumber = 9, LapTimeSec = 93.054, Valid = true,
            Corners = new[] { Corner(1, 0.20, 100, 120, 150, 3.00), Corner(2, 0.60, 80, 100, 130, 3.50) },
            SectorTimesSec = new[] { 31.0, 30.9, 31.154 },
        };
        var last = new LapRecord
        {
            LapNumber = 11, LapTimeSec = 93.42, Valid = true,
            Corners = new[] { Corner(1, 0.20, 84, 116, 150, 3.18), Corner(2, 0.60, 80, 100, 130, 3.50) },
            SectorTimesSec = new[] { 31.1, 31.0, 31.32 },
        };
        return new RaceEngineerState
        {
            Telemetry = snap,
            Fuel = fuel,
            Plan = RacePlanCalculator.Compute(fuel, snap, 30),
            Field = RaceFieldBuilder.Build(snap),
            Laps = new[] { best, last },
        };
    }

    [Fact]
    public void ResumoTrasOsNumerosDoEstadoEmPortugues()
    {
        var facts = FactSheet.Build(State());

        Assert.Contains("Sessão: Corrida; pista Interlagos; carro Ferrari 488 GT3; volta 12 de 40", facts);
        Assert.Contains("Posição: 3 de 6", facts);
        Assert.Contains("Combustível: 18,5 litros; consumo 2,40 litros por volta; autonomia 7 voltas; faltam 28 voltas", facts);
        Assert.Contains("Plano: 2 paradas; próxima parada entre as voltas", facts);
        Assert.Contains("Relativos: frente: João Silva carro 12, 0,6 segundos, 80 metros", facts);
        Assert.Contains("Incidentes: 4 de 17", facts);
        Assert.Contains("pista molhada (umidade 4)", facts);
        Assert.Contains("Melhor volta: 1:33.054 (volta 9)", facts);
        Assert.Contains("Última volta: 1:33.400", facts);
        Assert.Contains("Curvas (última volta vs melhor): curva 1: +0,18 segundos, freou 16 m mais cedo", facts);
        Assert.Contains("Box marcado:", facts);

        var semConexao = FactSheet.Build(new RaceEngineerState { Telemetry = new TelemetrySnapshot() });
        Assert.Contains("sem conexão", semConexao);
    }

    [Fact]
    public void ExtraiNumerosIncluindoTempos()
    {
        var numbers = FactSheet.Numbers("Sua volta foi 1:33.054, o gap 0,6 s, 120 m e 2.40 litros.");

        Assert.Contains(TimeSpan.FromSeconds(93.054).TotalSeconds, numbers.Select(n => Math.Round(n, 3)));
        Assert.Contains(0.6, numbers);
        Assert.Contains(120, numbers);
        Assert.Contains(2.4, numbers);
    }

    [Fact]
    public void ValidacaoAceitaSoNumerosDoResumo()
    {
        var facts = FactSheet.Build(State());

        Assert.True(FactSheet.Validate("Você tem 18,5 litros e faltam 28 voltas.", facts));
        Assert.True(FactSheet.Validate("Sua melhor volta foi 1:33.054.", facts));
        Assert.True(FactSheet.Validate("Tudo certo com o carro.", facts));   // sem numeros: conversa

        Assert.False(FactSheet.Validate("Você tem 25 litros e faltam 28 voltas.", facts));   // inventou 25
        Assert.False(FactSheet.Validate("Sua melhor volta foi 1:32.000.", facts));
        Assert.False(FactSheet.Validate("Você já completou 11 voltas.", facts));            // 11 nao esta no resumo
    }

    [Fact]
    public void PromptTemContratoDeAnswerERegras()
    {
        Assert.Contains("\"answer\"", LlmPrompt.System);
        Assert.Contains("SOMENTE números que aparecem no Contexto", LlmPrompt.System);
        var user = LlmPrompt.BuildUser("qual a temperatura?", "Clima: ar 21 graus; pista 26 graus");
        Assert.Contains("Contexto", user);
        Assert.Contains("Clima: ar 21 graus", user);
    }

    [Fact]
    public void ParseLeAnswerEIgnoraSeHouverAcaoOuMarkdown()
    {
        var s1 = LlmPrompt.Parse("{\"actions\":[],\"reply\":\"\",\"answer\":\"A temperatura do ar é 21 graus e a da pista 26 graus.\"}");
        Assert.NotNull(s1);
        Assert.Equal("A temperatura do ar é 21 graus e a da pista 26 graus.", s1!.Answer);
        Assert.Empty(s1.Actions);

        var comAcao = LlmPrompt.Parse("{\"actions\":[{\"intent\":\"GetFuelLevel\",\"phrase\":\"\"}],\"reply\":\"\",\"answer\":\"18 litros\"}");
        Assert.NotNull(comAcao);
        Assert.Equal("", comAcao!.Answer);   // com acao, a resposta vem do app

        // answer com markdown e descartado; sem acao/conversa junto, o Parse devolve null (fallback deterministico)
        Assert.Null(LlmPrompt.Parse("{\"actions\":[],\"reply\":\"\",\"answer\":\"**21 graus**\"}"));

        var vazio = LlmPrompt.Parse("{\"actions\":[],\"reply\":\"\",\"answer\":\"\"}");
        Assert.Null(vazio);
    }

    private sealed class FakeLlm : ILlmClient
    {
        private readonly LlmSuggestion? _reply;
        public FakeLlm(LlmSuggestion? reply) => _reply = reply;
        public Task<LlmSuggestion?> InterpretAsync(string text, string telemetrySummary, CancellationToken cancellationToken = default) => Task.FromResult(_reply);
    }

    private static (AiAssistant Assistant, CommandRouter Router, RaceEngineerService Engineer) Build(LlmSuggestion? llm)
    {
        var engineer = new RaceEngineerService(marginLaps: 0.5);
        var router = new CommandRouter(engineer);
        return (new AiAssistant(router, new FakeLlm(llm)), router, engineer);
    }

    [Fact]
    public async Task IaRespondePerguntaLivreComNumeroDoResumo()
    {
        var (assistant, _, _) = Build(new LlmSuggestion(Array.Empty<LlmAction>(), "", "{}", "A temperatura do ar é 21 graus e a da pista 26 graus."));
        var facts = FactSheet.Build(State());

        var reply = await assistant.AskAsync("qual a temperatura do ar e da pista?", facts);

        Assert.True(reply.Understood);
        Assert.True(reply.FromLlm);
        Assert.Equal("A temperatura do ar é 21 graus e a da pista 26 graus.", reply.Answer);
    }

    [Fact]
    public async Task IaQueInventaNumeroERejeitadaECaiNaRespostaFixa()
    {
        var (assistant, _, _) = Build(new LlmSuggestion(Array.Empty<LlmAction>(), "", "{}", "A temperatura da pista é 48 graus."));
        var facts = FactSheet.Build(State());

        var reply = await assistant.AskAsync("qual a temperatura do asfalto?", facts);

        Assert.True(reply.Understood);
        Assert.False(reply.FromLlm);
        Assert.Equal(AiAssistant.UnverifiedAnswerText, reply.Answer);
        Assert.Contains("Não tenho esse dado", reply.Answer);
    }

    [Fact]
    public async Task PerguntaDoVocabularioContinuaNoDeterministico()
    {
        var (assistant, _, engineer) = Build(new LlmSuggestion(Array.Empty<LlmAction>(), "", "{}", "resposta que nao deve ser usada"));
        engineer.Process(TestData.Race());
        var facts = FactSheet.Build(engineer.State);

        var reply = await assistant.AskAsync("quanto combustível eu tenho?", facts);

        Assert.False(reply.FromLlm);
        Assert.Equal(EngineerIntent.GetFuelLevel, reply.Intent);
    }
}
