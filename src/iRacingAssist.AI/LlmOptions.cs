using System.Net;

namespace iRacingAssist.AI;

public enum LlmProvider
{
    /// <summary>API estilo OpenAI: POST {Endpoint}/chat/completions (llama-server, LM Studio, vLLM, OpenAI...).</summary>
    OpenAiCompatible,

    /// <summary>Ollama: POST {Endpoint}/api/chat.</summary>
    Ollama,
}

public sealed record LlmOptions
{
    public LlmProvider Provider { get; init; } = LlmProvider.OpenAiCompatible;
    public string Endpoint { get; init; } = "http://localhost:8081/v1";
    public string Model { get; init; } = "";
    public int TimeoutMs { get; init; } = 4000;
    public int MaxTokens { get; init; } = 400;
    public int MaxActions { get; init; } = 3;

    /// <summary>Chave de API para provedores externos (Authorization: Bearer). Vazio = sem cabecalho.</summary>
    public string ApiKey { get; init; } = "";
}

/// <summary>Onde o endpoint aponta: local/LAN aceita campos proprietarios; externo nao.</summary>
public static class LlmEndpoints
{
    public static bool IsLocal(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint)) return false;
        if (!Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out var uri)) return false;
        var host = uri.Host;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host == "::1") return true;
        if (!host.Contains('.') && !IPAddress.TryParse(host, out _)) return true;   // nome de maquina na LAN
        if (IPAddress.TryParse(host, out var ip))
        {
            if (IPAddress.IsLoopback(ip)) return true;
            var bytes = ip.GetAddressBytes();
            if (bytes.Length == 4 && (bytes[0] == 10 || (bytes[0] == 192 && bytes[1] == 168) || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)))
            {
                return true;
            }

            return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal;
        }

        return false;
    }
}
