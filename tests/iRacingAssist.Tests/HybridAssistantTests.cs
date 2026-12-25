using System.Net;
using System.Text;
using System.Text.Json;
using iRacingAssist.AI;
using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Engineer;

namespace iRacingAssist.Tests;

public class HybridAssistantTests
{
    // ---------------------------------------------------------------- determinístico

    private static (CommandRouter Router, FakeSender Sender) BuildRouter()
    {
        var engineer = new RaceEngineerService(marginLaps: 0.5);
        var lap = 1;
        var fuel = 18.5 + 2.4 * 2;
        engineer.Process(TestData.Race(fuel: fuel, lap: lap));
        for (var i = 0; i < 2; i++)
        {
            lap++;
            fuel -= 2.4;
            engineer.Process(TestData.Race(fuel: fuel, lap: lap, lapsRemain: 9));
        }

        var sender = new FakeSender();
        var macros = ChatMacroLibrary.FromIni("[Autochat Messages]\nAutoChatStr1=Pitting In$\n");
        var dispatcher = new PitCommandDispatcher(sender, () => engineer.State, () => macros);
        return (new CommandRouter(engineer, dispatcher), sender);
    }

    private sealed class FakeLlm : ILlmClient
    {
        private readonly Func<LlmSuggestion?> _reply;
        public int Calls { get; private set; }
        public string? LastText { get; private set; }
        public string? LastSummary { get; private set; }

        public FakeLlm(Func<LlmSuggestion?> reply) => _reply = reply;

        public Task<LlmSuggestion?> InterpretAsync(string text, string telemetrySummary, CancellationToken cancellationToken = default)
        {
            Calls++;
            LastText = text;
            LastSummary = telemetrySummary;
            return Task.FromResult(_reply());
        }
    }

    [Fact]
    public void ConsumoMedioViraIntencaoEProsa()
    {
        var (router, _) = BuildRouter();

        var result = router.Route("Engenheiro, quanto estou gastando?");

        Assert.Equal(EngineerIntent.GetConsumption, result.Intent);
        Assert.Contains("2,40", result.Answer);
        Assert.Contains("por volta", result.Answer);
    }

    [Fact]
    public void EncadeamentoDepoisDoConsumo()
    {
        var (router, _) = BuildRouter();
        router.Route("quanto estou gastando");

        var finish = router.Route("e para terminar?");
        Assert.Equal(EngineerIntent.GetFuelToEnd, finish.Intent);
        Assert.True(finish.Understood);

        var laps = router.Route("e quantas voltas?");
        Assert.Equal(EngineerIntent.GetAutonomy, laps.Intent);
    }

    [Fact]
    public void FraseCompostaDeterministica_ExecutaAsDuasPartes()
    {
        var (router, sender) = BuildRouter();

        var result = router.Route("coloca 30 litros no box e não troca os pneus");

        Assert.True(result.Understood);
        Assert.Contains("30 litros", result.Answer);
        Assert.Contains("pneus", result.Answer);
        Assert.True(sender.PitCommands.Count >= 2, "combustível e limpeza de pneus precisam ter sido enviados");
    }

    [Fact]
    public void FraseCompostaComParteDesconhecida_NaoExecutaNada()
    {
        var (router, sender) = BuildRouter();

        var result = router.Route("coloca 30 litros no box e me serve um café");

        Assert.True(result.Understood);   // a frase inteira ainda é o comando de combustível
        Assert.Contains("30 litros", result.Answer);
        Assert.Single(sender.PitCommands);
    }

    [Fact]
    public void EncadeamentoSemAssuntoAnterior_NaoInventa()
    {
        var (router, _) = BuildRouter();

        Assert.False(router.Route("e para terminar?").Understood);
    }

    [Fact]
    public void FraseLongaNaoEhEncadeamento()
    {
        var (router, _) = BuildRouter();
        router.Route("quanto estou gastando");

        Assert.False(router.Route("e para terminar a prova inteira com o carro do jeito que ta agora mesmo").Understood);
    }

    // ---------------------------------------------------------------- prompt / parse

    [Fact]
    public void ParseLeJsonSimples()
    {
        var suggestion = LlmPrompt.Parse("""{"actions":[{"intent":"GetPosition","phrase":""}],"reply":""}""");

        Assert.NotNull(suggestion);
        Assert.Equal("GetPosition", Assert.Single(suggestion!.Actions).Intent);
    }

    [Fact]
    public void ParseAceitaBlocoMarkdown()
    {
        var content = "```json\n{\"actions\":[],\"reply\":\"Bom dia, piloto\"}\n```";

        var suggestion = LlmPrompt.Parse(content);

        Assert.NotNull(suggestion);
        Assert.Equal("Bom dia, piloto", suggestion!.Reply);
        Assert.Empty(suggestion.Actions);
    }

    [Fact]
    public void ParseDescartaIntencaoDesconhecidaEAcaoSemFrase()
    {
        var content = """
            {"actions":[
              {"intent":"DeleteFiles","phrase":"apaga tudo"},
              {"intent":"CarCommand","phrase":""},
              {"intent":"CarCommand","phrase":"coloca 30 litros no box"},
              {"intent":"getposition","phrase":""}
            ],"reply":""}
            """;

        var suggestion = LlmPrompt.Parse(content);

        Assert.NotNull(suggestion);
        Assert.Equal(2, suggestion!.Actions.Count);
        Assert.Equal("CarCommand", suggestion.Actions[0].Intent);
        Assert.Equal("coloca 30 litros no box", suggestion.Actions[0].Phrase);
        Assert.Equal("GetPosition", suggestion.Actions[1].Intent);
    }

    [Fact]
    public void RespostaDeConversaComNumeroEhRejeitada()
    {
        Assert.Null(LlmPrompt.Parse("""{"actions":[],"reply":"Você tem 18 litros e 9 voltas."}"""));
    }

    [Fact]
    public void ReplySomeQuandoHaAcoes()
    {
        var suggestion = LlmPrompt.Parse("""{"actions":[{"intent":"GetPosition","phrase":""}],"reply":"Boa pergunta, já vou ver"}""");

        Assert.Equal("", suggestion!.Reply);
    }

    [Fact]
    public void LimitaNumeroDeAcoes()
    {
        var content = """
            {"actions":[
              {"intent":"GetPosition","phrase":""},{"intent":"GetLapTimes","phrase":""},{"intent":"GetFuelLevel","phrase":""},
              {"intent":"GetAutonomy","phrase":""},{"intent":"GetBoxStatus","phrase":""}
            ],"reply":""}
            """;

        var suggestion = LlmPrompt.Parse(content, maxActions: 3);

        Assert.Equal(3, suggestion!.Actions.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("não é json")]
    [InlineData("{\"actions\":\"x\"}")]
    public void ConteudoInvalidoDevolveNull(string content)
    {
        Assert.Null(LlmPrompt.Parse(content));
    }

    // ---------------------------------------------------------------- assistente (determinístico primeiro)

    [Fact]
    public async Task DeterministicoNaoChamaAInternet()
    {
        var (router, _) = BuildRouter();
        var llm = new FakeLlm(() => new LlmSuggestion(Array.Empty<LlmAction>(), "não devia ser chamado", ""));
        var ai = new AiAssistant(router, llm);

        var reply = await ai.AskAsync("quanto combustível tenho", "contexto");

        Assert.True(reply.Understood);
        Assert.False(reply.FromLlm);
        Assert.Equal(0, llm.Calls);
        Assert.Contains("18,5", reply.Answer);
    }

    [Fact]
    public async Task IaInterpretaDuasAcoesNaMesmaFrase()
    {
        var (router, sender) = BuildRouter();
        var llm = new FakeLlm(() => new LlmSuggestion(new[]
        {
            new LlmAction("CarCommand", "pneu de chuva"),
            new LlmAction("CarCommand", "ativa o reparo rápido"),
        }, "", "{}"));
        var ai = new AiAssistant(router, llm);

        var reply = await ai.AskAsync("quero chuva e conserto rápido", "pista Interlagos");

        Assert.True(reply.Understood);
        Assert.True(reply.FromLlm);
        Assert.Equal(1, llm.Calls);
        Assert.Equal("pista Interlagos", llm.LastSummary);
        Assert.Equal(2, reply.Intents.Count(i => i == EngineerIntent.CarCommand));
        Assert.Equal(2, sender.PitCommands.Count);
    }

    [Fact]
    public async Task IaPropoeComandoQueOValidadorRecusa_NadaEhEnviado()
    {
        var (router, sender) = BuildRouter();
        var llm = new FakeLlm(() => new LlmSuggestion(new[] { new LlmAction("CarCommand", "teleporta para a frente") }, "", "{}"));
        var ai = new AiAssistant(router, llm);

        var reply = await ai.AskAsync("me joga pra primeira posição", "pista Interlagos");

        Assert.False(reply.Understood);
        Assert.Empty(sender.PitCommands);
        Assert.Contains("Não entendi", reply.Answer);
    }

    [Fact]
    public async Task IaMapeiaPerguntaParaIntencaoConhecida()
    {
        var (router, _) = BuildRouter();
        var llm = new FakeLlm(() => new LlmSuggestion(new[] { new LlmAction("GetAutonomy", "") }, "", "{}"));
        var ai = new AiAssistant(router, llm);

        var reply = await ai.AskAsync("será que o tanque aguenta até o final?", "contexto");

        Assert.True(reply.FromLlm);
        Assert.Equal(EngineerIntent.GetAutonomy, reply.Intent);
        Assert.Contains("voltas", reply.Answer);
    }

    [Fact]
    public async Task IaSemResposta_CaiNaMensagemDeterministica()
    {
        var (router, _) = BuildRouter();
        var llm = new FakeLlm(() => null);
        var ai = new AiAssistant(router, llm);

        var reply = await ai.AskAsync("blá blá blá", "contexto");

        Assert.False(reply.Understood);
        Assert.Contains("Não entendi", reply.Answer);
    }

    [Fact]
    public async Task ConversaSimplesUsaOReplyDaIA()
    {
        var (router, _) = BuildRouter();
        var llm = new FakeLlm(() => new LlmSuggestion(Array.Empty<LlmAction>(), "Tudo certo por aqui, piloto.", "{}"));
        var ai = new AiAssistant(router, llm);

        var reply = await ai.AskAsync("e aí engenheiro, beleza?", "contexto");

        Assert.True(reply.Understood);
        Assert.Equal("Tudo certo por aqui, piloto.", reply.Answer);
    }

    // ---------------------------------------------------------------- clientes HTTP

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, string?, HttpResponseMessage> _responder;
        private readonly TimeSpan? _delay;
        public List<(string Url, string? Body)> Requests { get; } = new();

        public StubHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> responder, TimeSpan? delay = null)
        {
            _responder = responder;
            _delay = delay;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.RequestUri!.ToString(), body));
            if (_delay is { } delay)
            {
                await Task.Delay(delay, cancellationToken);
            }

            return _responder(request, body);
        }
    }

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private const string OpenAiResponse =
        """{"choices":[{"message":{"role":"assistant","content":"{\"actions\":[{\"intent\":\"CarCommand\",\"phrase\":\"coloca 30 litros no box\"}],\"reply\":\"\"}"}}]}""";

    private const string OllamaResponse =
        """{"message":{"role":"assistant","content":"{\"actions\":[{\"intent\":\"GetPosition\",\"phrase\":\"\"}],\"reply\":\"\"}"},"done":true}""";

    [Fact]
    public async Task ClienteOpenAi_MontaRequisicaoEValidaResposta()
    {
        var handler = new StubHandler((_, _) => Json(OpenAiResponse));
        var client = new OpenAiCompatibleLlmClient(new LlmOptions { Endpoint = "http://localhost:9999/v1", Model = "modelo-teste" }, handler);

        var suggestion = await client.InterpretAsync("trinta no tanque", "pista Interlagos");

        Assert.NotNull(suggestion);
        Assert.Equal("CarCommand", suggestion!.Actions[0].Intent);
        Assert.Equal("coloca 30 litros no box", suggestion.Actions[0].Phrase);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("http://localhost:9999/v1/chat/completions", request.Url);
        Assert.Contains("\"model\":\"modelo-teste\"", request.Body);
        Assert.Contains("pista Interlagos", request.Body);
        Assert.Contains("trinta no tanque", request.Body);
    }

    [Fact]
    public async Task ClienteOpenAi_ResolveOModeloQuandoVazio()
    {
        var handler = new StubHandler((request, _) =>
            request.RequestUri!.AbsolutePath.EndsWith("/models")
                ? Json("""{"data":[{"id":"qwen3-coder-30b-a3b"}]}""")
                : Json(OpenAiResponse));
        var client = new OpenAiCompatibleLlmClient(new LlmOptions { Endpoint = "http://localhost:9999/v1" }, handler);

        var suggestion = await client.InterpretAsync("trinta no tanque", "");

        Assert.NotNull(suggestion);
        Assert.Equal(2, handler.Requests.Count);
        Assert.EndsWith("/v1/models", handler.Requests[0].Url);
        Assert.Contains("qwen3-coder-30b-a3b", handler.Requests[1].Body);
    }

    [Fact]
    public async Task ClienteOpenAi_ErroHttpDevolveNull()
    {
        var handler = new StubHandler((_, _) => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var client = new OpenAiCompatibleLlmClient(new LlmOptions { Endpoint = "http://localhost:9999/v1", Model = "m" }, handler);

        Assert.Null(await client.InterpretAsync("teste", ""));
    }

    [Fact]
    public async Task ClienteOpenAi_TimeoutDevolveNull()
    {
        var handler = new StubHandler((_, _) => Json(OpenAiResponse), TimeSpan.FromSeconds(5));
        var client = new OpenAiCompatibleLlmClient(new LlmOptions { Endpoint = "http://localhost:9999/v1", Model = "m", TimeoutMs = 500 }, handler);

        var started = DateTime.UtcNow;
        var result = await client.InterpretAsync("teste", "");

        Assert.Null(result);
        Assert.True((DateTime.UtcNow - started).TotalSeconds < 3, "o timeout curto precisa cortar a chamada");
    }

    [Fact]
    public async Task ClienteOllama_UsaApiChat()
    {
        var handler = new StubHandler((request, _) =>
            request.RequestUri!.AbsolutePath.EndsWith("/api/tags")
                ? Json("""{"models":[{"name":"qwen3:8b"}]}""")
                : Json(OllamaResponse));
        var client = new OllamaLlmClient(new LlmOptions { Provider = LlmProvider.Ollama, Endpoint = "http://localhost:11434" }, handler);

        var suggestion = await client.InterpretAsync("onde estou?", "");

        Assert.NotNull(suggestion);
        Assert.Equal("GetPosition", suggestion!.Actions[0].Intent);
        Assert.Equal("http://localhost:11434/api/chat", handler.Requests[^1].Url);
        Assert.Contains("\"model\":\"qwen3:8b\"", handler.Requests[^1].Body);
    }
}
