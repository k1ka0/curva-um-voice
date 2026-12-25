using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;

namespace iRacingAssist.AI;

/// <summary>Cliente para servidores com API estilo OpenAI (llama-server, LM Studio, vLLM, Groq, OpenRouter...).</summary>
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
            using var response = await PostAsync(model, text, telemetrySummary, LlmEndpoints.IsLocal(_options.Endpoint), cts.Token);
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                // provedores externos recusam campos que nao existem na API deles: tenta de novo sem o chat_template_kwargs
                using var retry = await PostAsync(model, text, telemetrySummary, includeTemplateKwargs: false, cts.Token);
                return await ReadSuggestionAsync(retry, cts.Token);
            }

            return await ReadSuggestionAsync(response, cts.Token);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task<HttpResponseMessage> PostAsync(string model, string text, string telemetrySummary, bool includeTemplateKwargs, CancellationToken token)
    {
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
        };

        if (includeTemplateKwargs)
        {
            // modelos de raciocinio (Qwen3/Ornith etc.): sem isso o content vem vazio e os tokens vao para reasoning_content
            body["chat_template_kwargs"] = new Dictionary<string, object> { ["enable_thinking"] = false };
        }

        using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        AddAuthorization(request);
        return await _http.SendAsync(request, token);
    }

    private async Task<LlmSuggestion?> ReadSuggestionAsync(HttpResponseMessage response, CancellationToken token)
    {
        if (!response.IsSuccessStatusCode) return null;
        var json = await response.Content.ReadAsStringAsync(token);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0) return null;
        var message = choices[0].GetProperty("message");
        var answer = ReadContent(message, "content");
        if (string.IsNullOrWhiteSpace(answer)) answer = ReadContent(message, "reasoning_content");
        return LlmPrompt.Parse(answer, _options.MaxActions);
    }

    private void AddAuthorization(HttpRequestMessage request)
    {
        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _options.ApiKey.Trim());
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
            using var request = new HttpRequestMessage(HttpMethod.Get, Combine(_options.Endpoint, "models"));
            AddAuthorization(request);
            using var response = await _http.SendAsync(request, token);
            var json = await response.Content.ReadAsStringAsync(token);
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

public sealed record LlmProbeResult(bool Ok, string Model, long LatencyMs, string Detail);

/// <summary>Botao "Testar conexao" da tela de Configuracao: lista o modelo e faz uma chamada minima.</summary>
public static class LlmProbe
{
    public static async Task<LlmProbeResult> RunAsync(LlmOptions options, HttpMessageHandler? handler = null, CancellationToken cancellationToken = default)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            using var http = handler is null ? new HttpClient() : new HttpClient(handler);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(1500, options.TimeoutMs)));
            var endpoint = (options.Endpoint ?? "").Trim().TrimEnd('/');
            if (endpoint.Length == 0) return new LlmProbeResult(false, "", 0, "endpoint vazio");

            var ollama = options.Provider == LlmProvider.Ollama;
            var url = ollama ? endpoint + "/api/tags" : endpoint + "/models";
            using var listRequest = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(options.ApiKey))
            {
                listRequest.Headers.TryAddWithoutValidation("Authorization", "Bearer " + options.ApiKey.Trim());
            }

            using var listResponse = await http.SendAsync(listRequest, cts.Token);
            var listBody = await listResponse.Content.ReadAsStringAsync(cts.Token);
            if (!listResponse.IsSuccessStatusCode)
            {
                return new LlmProbeResult(false, "", watch.ElapsedMilliseconds, $"GET {url} -> {(int)listResponse.StatusCode} {Short(listBody)}");
            }

            var model = ReadFirstModel(listBody, ollama);
            if (model.Length == 0) return new LlmProbeResult(false, "", watch.ElapsedMilliseconds, "servidor respondeu, mas nenhum modelo foi listado");

            var chatUrl = ollama ? endpoint + "/api/chat" : endpoint + "/chat/completions";
            var chatBody = ollama
                ? JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    ["model"] = model,
                    ["messages"] = new object[] { new { role = "user", content = "Responda so: ok" } },
                    ["stream"] = false,
                    ["think"] = false,
                    ["options"] = new Dictionary<string, object> { ["num_predict"] = 8 },
                })
                : JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    ["model"] = model,
                    ["messages"] = new object[] { new { role = "user", content = "Responda so: ok" } },
                    ["temperature"] = 0,
                    ["max_tokens"] = 16,
                    ["stream"] = false,
                },
                    new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });

            using var chatRequest = new HttpRequestMessage(HttpMethod.Post, chatUrl) { Content = new StringContent(chatBody, Encoding.UTF8, "application/json") };
            if (!string.IsNullOrWhiteSpace(options.ApiKey))
            {
                chatRequest.Headers.TryAddWithoutValidation("Authorization", "Bearer " + options.ApiKey.Trim());
            }

            using var chatResponse = await http.SendAsync(chatRequest, cts.Token);
            var chatText = await chatResponse.Content.ReadAsStringAsync(cts.Token);
            watch.Stop();
            if (!chatResponse.IsSuccessStatusCode)
            {
                return new LlmProbeResult(false, model, watch.ElapsedMilliseconds, $"POST {chatUrl} -> {(int)chatResponse.StatusCode} {Short(chatText)}");
            }

            var reply = ReadReply(chatText, ollama);
            return new LlmProbeResult(true, model, watch.ElapsedMilliseconds,
                $"respondeu: \"{Short(reply, 60)}\"");
        }
        catch (OperationCanceledException)
        {
            watch.Stop();
            return new LlmProbeResult(false, "", watch.ElapsedMilliseconds, $"tempo esgotado após {options.TimeoutMs} ms");
        }
        catch (HttpRequestException ex)
        {
            watch.Stop();
            return new LlmProbeResult(false, "", watch.ElapsedMilliseconds, $"falha de conexão: {ex.Message}");
        }
        catch (Exception ex)
        {
            watch.Stop();
            return new LlmProbeResult(false, "", watch.ElapsedMilliseconds, ex.Message);
        }
    }

    private static string ReadFirstModel(string json, bool ollama)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (ollama)
            {
                var models = doc.RootElement.GetProperty("models");
                return models.GetArrayLength() > 0 ? models[0].GetProperty("name").GetString() ?? "" : "";
            }

            var data = doc.RootElement.GetProperty("data");
            return data.GetArrayLength() > 0 ? data[0].GetProperty("id").GetString() ?? "" : "";
        }
        catch (Exception)
        {
            return "";
        }
    }

    private static string ReadReply(string json, bool ollama)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (ollama)
            {
                return doc.RootElement.GetProperty("message").GetProperty("content").GetString() ?? "";
            }

            return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
        }
        catch (Exception)
        {
            return "";
        }
    }

    private static string Short(string? text, int max = 160)
    {
        var value = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        return value.Length <= max ? value : value[..max] + "…";
    }
}
