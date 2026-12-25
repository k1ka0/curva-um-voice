using System.Net;
using System.Text;
using iRacingAssist.AI;
using iRacingAssist.Core.Engineer;

namespace iRacingAssist.Tests;

public class LlmSettingsTests
{
    [Theory]
    [InlineData("http://localhost:8081/v1", true)]
    [InlineData("http://127.0.0.1:11434", true)]
    [InlineData("http://192.168.0.50:8081/v1", true)]
    [InlineData("http://10.0.0.7:8081/v1", true)]
    [InlineData("http://172.20.1.3:8081/v1", true)]
    [InlineData("http://xeon:8081/v1", true)]
    [InlineData("https://api.groq.com/openai/v1", false)]
    [InlineData("https://openrouter.ai/api/v1", false)]
    [InlineData("http://172.32.0.1:8081/v1", false)]
    [InlineData("", false)]
    [InlineData("nao-e-url", false)]
    public void EndpointLocalEhReconhecido(string endpoint, bool esperado)
    {
        Assert.Equal(esperado, LlmEndpoints.IsLocal(endpoint));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, string?, HttpResponseMessage> _responder;
        public List<(string Url, string? Body, string? Authorization)> Requests { get; } = new();

        public StubHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> responder) => _responder = responder;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            var auth = request.Headers.Authorization?.ToString() ?? (request.Headers.TryGetValues("Authorization", out var values) ? string.Join(",", values) : null);
            Requests.Add((request.RequestUri!.ToString(), body, auth));
            return _responder(request, body);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private const string ModelsJson = "{\"data\":[{\"id\":\"ornith-9b\"}]}";
    private const string ChatJson = "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"{\\\"actions\\\":[{\\\"intent\\\":\\\"GetConsumption\\\",\\\"phrase\\\":\\\"\\\"}]}\"}}]}";

    private static StubHandler ClientStub() => new((req, body) =>
        req.RequestUri!.AbsolutePath.EndsWith("/models") ? Json(ModelsJson) : Json(ChatJson));

    [Fact]
    public async Task ClienteEnviaChaveDeApiNoCabecalho()
    {
        var handler = ClientStub();
        var client = new OpenAiCompatibleLlmClient(new LlmOptions { Endpoint = "https://api.exemplo.com/v1", ApiKey = "sk-teste-123" }, handler);

        var result = await client.InterpretAsync("quanto to queimando de gasosa", "contexto");

        Assert.NotNull(result);
        Assert.Contains(handler.Requests, r => r.Authorization == "Bearer sk-teste-123");
    }

    [Fact]
    public async Task ClienteSemChaveNaoMandaCabecalho()
    {
        var handler = ClientStub();
        var client = new OpenAiCompatibleLlmClient(new LlmOptions { Endpoint = "http://localhost:8081/v1" }, handler);

        await client.InterpretAsync("quanto to queimando", "contexto");

        Assert.All(handler.Requests, r => Assert.Null(r.Authorization));
    }

    [Fact]
    public async Task ClienteMandaChatTemplateKwargsSoEmEndpointLocal()
    {
        var local = ClientStub();
        await new OpenAiCompatibleLlmClient(new LlmOptions { Endpoint = "http://localhost:8081/v1" }, local).InterpretAsync("oi", "c");
        Assert.Contains(local.Requests, r => r.Body is not null && r.Body.Contains("chat_template_kwargs"));

        var externo = ClientStub();
        await new OpenAiCompatibleLlmClient(new LlmOptions { Endpoint = "https://api.groq.com/openai/v1" }, externo).InterpretAsync("oi", "c");
        Assert.DoesNotContain(externo.Requests, r => r.Body is not null && r.Body.Contains("chat_template_kwargs"));
    }

    [Fact]
    public async Task ClienteReenviaSemKwargsQuandoServidorLocalRejeitaCom400()
    {
        var handler = new StubHandler((req, body) =>
        {
            if (!req.RequestUri!.AbsolutePath.EndsWith("/chat/completions")) return Json(ModelsJson);
            return body is not null && body.Contains("chat_template_kwargs")
                ? Json("{\"error\":\"unknown field\"}", HttpStatusCode.BadRequest)
                : Json(ChatJson);
        });
        var client = new OpenAiCompatibleLlmClient(new LlmOptions { Endpoint = "http://localhost:8081/v1" }, handler);

        var result = await client.InterpretAsync("quanto to queimando", "contexto");

        Assert.NotNull(result);
        var posts = handler.Requests.Where(r => r.Url.EndsWith("/chat/completions")).ToList();
        Assert.Equal(2, posts.Count);
        Assert.Contains("chat_template_kwargs", posts[0].Body);
        Assert.DoesNotContain("chat_template_kwargs", posts[1].Body);
    }

    [Fact]
    public async Task ClienteLeReasoningContentQuandoContentVemVazio()
    {
        const string reasoning = """{"choices":[{"message":{"role":"assistant","content":"","reasoning_content":"{\"actions\":[{\"intent\":\"GetFuelLevel\",\"phrase\":\"\"}]}"}}]}""";
        var handler = new StubHandler((req, _) => req.RequestUri!.AbsolutePath.EndsWith("/models") ? Json(ModelsJson) : Json(reasoning));
        var client = new OpenAiCompatibleLlmClient(new LlmOptions { Endpoint = "http://localhost:8081/v1" }, handler);

        var result = await client.InterpretAsync("quanto de gasosa", "contexto");

        Assert.NotNull(result);
        Assert.Equal("GetFuelLevel", result!.Actions[0].Intent);
    }

    [Fact]
    public async Task ProvaDeConexaoOkDevolveModeloELatencia()
    {
        var handler = new StubHandler((req, _) => req.RequestUri!.AbsolutePath.EndsWith("/models")
            ? Json(ModelsJson)
            : Json("{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"ok\"}}]}"));

        var result = await LlmProbe.RunAsync(new LlmOptions { Endpoint = "http://localhost:8081/v1" }, handler);

        Assert.True(result.Ok, result.Detail);
        Assert.Equal("ornith-9b", result.Model);
        Assert.Contains("ok", result.Detail);
    }

    [Fact]
    public async Task ProvaDeConexaoComChaveMandaCabecalho()
    {
        var handler = new StubHandler((req, _) => req.RequestUri!.AbsolutePath.EndsWith("/models")
            ? Json(ModelsJson)
            : Json("{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"ok\"}}]}"));

        await LlmProbe.RunAsync(new LlmOptions { Endpoint = "https://api.exemplo.com/v1", ApiKey = "sk-abc" }, handler);

        Assert.All(handler.Requests, r => Assert.Equal("Bearer sk-abc", r.Authorization));
    }

    [Fact]
    public async Task ProvaDeConexaoComErroHttpRelataStatus()
    {
        var handler = new StubHandler((_, _) => Json("{\"error\":\"invalid api key\"}", HttpStatusCode.Unauthorized));

        var result = await LlmProbe.RunAsync(new LlmOptions { Endpoint = "https://api.exemplo.com/v1" }, handler);

        Assert.False(result.Ok);
        Assert.Contains("401", result.Detail);
    }

    [Fact]
    public async Task ProvaDeConexaoFalaComOllama()
    {
        var handler = new StubHandler((req, _) => req.RequestUri!.AbsolutePath.EndsWith("/api/tags")
            ? Json("{\"models\":[{\"name\":\"qwen3-voz:latest\"}]}")
            : Json("{\"message\":{\"role\":\"assistant\",\"content\":\"ok\"},\"done\":true}"));

        var result = await LlmProbe.RunAsync(new LlmOptions { Provider = LlmProvider.Ollama, Endpoint = "http://localhost:11434" }, handler);

        Assert.True(result.Ok, result.Detail);
        Assert.Equal("qwen3-voz:latest", result.Model);
        Assert.Contains(handler.Requests, r => r.Url.EndsWith("/api/chat"));
    }

    [Fact]
    public void MargemDoEngenheiroPodeSerAlteradaEmRuntime()
    {
        var engineer = new RaceEngineerService(marginLaps: 0.5);
        engineer.MarginLaps = 1.25;
        Assert.Equal(1.25, engineer.MarginLaps);
        engineer.MarginLaps = -3;
        Assert.Equal(0, engineer.MarginLaps);
    }
}
