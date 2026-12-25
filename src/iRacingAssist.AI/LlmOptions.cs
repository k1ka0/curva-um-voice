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
}
