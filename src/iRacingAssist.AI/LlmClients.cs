using System.Text;
using System.Text.Json;

namespace iRacingAssist.AI;

/// <summary>Cliente para servidores com API estilo OpenAI (llama-server, LM Studio, vLLM, OpenAI...).</summary>
public sealed class OpenAiCompatibleLlmClient : ILlmClient
{
    private readonly LlmOptions _options;
    private readonly HttpClient _http;
    private string? _resolvedModel;
    private readonly SemaphoreSlim _modelLock = new(1, 1);

    public OpenAiCompatibleLlmClient(LlmOptions options, HttpMessageHandler? handler = null)
    {
        _options = options;
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
    }

    public async Task<LlmSuggestion?> InterpretAsync(string text, string telemetrySummary, CancellationToken cancellationToken = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(500, _options.TimeoutMs)));

            var model = await ResolveModelAsync(cts.Token);
            var url = Combine(_options.Endpoint, "chat/completions");
            var body = new Dictionary<string, object>
            {
                ["model"] = model,
                ["messages"] = new object[]
                {
                    new { role = "system", content = LlmPrompt.System },
                    new { role = "user", content = LlmPrompt.BuildUser(text, telemetrySummary) },
                },
                ["temperature"] = 0,
                ["max_tokens"] = _options.MaxTokens,
                ["stream"] = false,
                // modelos de raciocinio (Qwen3/Ornith etc.): sem isso o content vem vazio e os tokens
                // todos vao para reasoning_content; servidores que nao conhecem o campo ignoram
                ["chat_template_kwargs"] = new Dictionary<string, object> { ["enable_thinking"] = false },
            };
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync(url, content, cts.Token);
            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync(cts.Token);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0) return null;
            var message = choices[0].GetProperty("message");
            var answer = ReadContent(message, "content");
            if (string.IsNullOrWhiteSpace(answer)) answer = ReadContent(message, "reasoning_content");
            return LlmPrompt.Parse(answer, _options.MaxActions);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<string> ResolveModelAsync(CancellationToken token)
    {
        if (!string.IsNullOrWhiteSpace(_options.Model)) return _options.Model;
        if (_resolvedModel is not null) return _resolvedModel;

        await _modelLock.WaitAsync(token);
        try
        {
            if (_resolvedModel is not null) return _resolvedModel;
            var url = Combine(_options.Endpoint, "models");
            var json = await _http.GetStringAsync(url, token);
            using var doc = JsonDocument.Parse(json);
            _resolvedModel = doc.RootElement.GetProperty("data")[0].GetProperty("id").GetString() ?? "";
            return _resolvedModel;
        }
        catch (Exception)
        {
            return _resolvedModel ?? "";
        }
        finally
        {
            _modelLock.Release();
        }
    }

    internal static string? ReadContent(JsonElement message, string property)
    {
        if (message.ValueKind != JsonValueKind.Object) return null;
        if (!message.TryGetProperty(property, out var element)) return null;
        return element.ValueKind == JsonValueKind.String ? element.GetString() : null;
    }

    private static string Combine(string endpoint, string path) =>
        endpoint.TrimEnd('/') + "/" + path.TrimStart('/');
}

/// <summary>Cliente para Ollama (POST /api/chat).</summary>
public sealed class OllamaLlmClient : ILlmClient
{
    private readonly LlmOptions _options;
    private readonly HttpClient _http;
    private string? _resolvedModel;

    public OllamaLlmClient(LlmOptions options, HttpMessageHandler? handler = null)
    {
        _options = options;
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
    }

    public async Task<LlmSuggestion?> InterpretAsync(string text, string telemetrySummary, CancellationToken cancellationToken = default)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(500, _options.TimeoutMs)));

            var model = await ResolveModelAsync(cts.Token);
            if (model.Length == 0) return null;

            var url = _options.Endpoint.TrimEnd('/') + "/api/chat";
            var body = new Dictionary<string, object>
            {
                ["model"] = model,
                ["messages"] = new object[]
                {
                    new { role = "system", content = LlmPrompt.System },
                    new { role = "user", content = LlmPrompt.BuildUser(text, telemetrySummary) },
                },
                ["stream"] = false,
                ["think"] = false,
                ["options"] = new Dictionary<string, object> { ["temperature"] = 0, ["num_predict"] = _options.MaxTokens },
            };
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync(url, content, cts.Token);
            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync(cts.Token);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("message", out var message)) return null;
            var answer = OpenAiCompatibleLlmClient.ReadContent(message, "content");
            if (string.IsNullOrWhiteSpace(answer)) answer = OpenAiCompatibleLlmClient.ReadContent(message, "reasoning_content");
            return LlmPrompt.Parse(answer, _options.MaxActions);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<string> ResolveModelAsync(CancellationToken token)
    {
        if (!string.IsNullOrWhiteSpace(_options.Model)) return _options.Model;
        if (_resolvedModel is not null) return _resolvedModel;

        var json = await _http.GetStringAsync(_options.Endpoint.TrimEnd('/') + "/api/tags", token);
        using var doc = JsonDocument.Parse(json);
        _resolvedModel = doc.RootElement.GetProperty("models")[0].GetProperty("name").GetString() ?? "";
        return _resolvedModel;
    }
}
