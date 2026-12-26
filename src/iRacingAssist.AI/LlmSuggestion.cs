namespace iRacingAssist.AI;

/// <summary>Uma acao que o modelo propos: nome da intencao + frase no vocabulario do app (comandos).</summary>
public sealed record LlmAction(string Intent, string Phrase);

public sealed record LlmSuggestion(IReadOnlyList<LlmAction> Actions, string Reply, string RawContent, string Answer = "");

public interface ILlmClient
{
    /// <summary>Interpreta a fala do piloto. Devolve null em timeout, erro ou resposta invalida (fallback deterministico).</summary>
    Task<LlmSuggestion?> InterpretAsync(string text, string telemetrySummary, CancellationToken cancellationToken = default);
}
