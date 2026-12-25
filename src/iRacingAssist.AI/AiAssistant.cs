using iRacingAssist.Core.Commands;

namespace iRacingAssist.AI;

public sealed record AssistantReply(
    string Answer,
    EngineerIntent Intent,
    bool Understood,
    bool FromLlm,
    IReadOnlyList<EngineerIntent> Intents);

/// <summary>
/// Hibrido (docs/010): o determinístico responde primeiro; a IA local só entra quando o
/// interpretador deterministico nao entendeu. A IA nunca executa nada direto: ela propoe
/// intencoes/frases que voltam pelo mesmo validador e pelo mesmo dispatcher do app.
/// </summary>
public sealed class AiAssistant
{
    private readonly CommandRouter _router;
    private readonly ILlmClient _llm;
    private readonly Action<string>? _log;
    private readonly int _maxActions;

    public AiAssistant(CommandRouter router, ILlmClient llm, Action<string>? log = null, int maxActions = 3)
    {
        _router = router;
        _llm = llm;
        _log = log;
        _maxActions = Math.Clamp(maxActions, 1, 5);
    }

    public async Task<AssistantReply> AskAsync(string text, string telemetrySummary, CancellationToken cancellationToken = default)
    {
        var deterministic = _router.Route(text);
        if (deterministic.Understood)
        {
            return new AssistantReply(deterministic.Answer, deterministic.Intent, true, false, new[] { deterministic.Intent });
        }

        var suggestion = await _llm.InterpretAsync(text, telemetrySummary, cancellationToken);
        if (suggestion is null)
        {
            _log?.Invoke("IA indisponível ou sem resposta válida; mantendo a resposta determinística.");
            return new AssistantReply(deterministic.Answer, EngineerIntent.Unknown, false, false, Array.Empty<EngineerIntent>());
        }

        var answers = new List<string>();
        var intents = new List<EngineerIntent>();
        foreach (var action in suggestion.Actions.Take(_maxActions))
        {
            if (action.Intent is "CarCommand" or "ChatCommand")
            {
                var routed = _router.Route(action.Phrase);
                if (!routed.Understood)
                {
                    _log?.Invoke($"IA propôs '{action.Phrase}', mas o validador de comandos recusou; nada enviado.");
                    continue;
                }

                _log?.Invoke($"IA mapeou '{text}' -> comando validado '{action.Phrase}'.");
                answers.Add(routed.Answer);
                intents.Add(routed.Intent);
                continue;
            }

            if (Enum.TryParse<EngineerIntent>(action.Intent, true, out var intent) && intent != EngineerIntent.Unknown)
            {
                var routed = _router.AnswerIntent(intent);
                _log?.Invoke($"IA mapeou '{text}' -> intenção {intent}.");
                answers.Add(routed.Answer);
                intents.Add(intent);
            }
        }

        if (answers.Count > 0)
        {
            var unique = answers.Distinct().ToArray();
            return new AssistantReply(string.Join(" ", unique), intents[0], true, true, intents);
        }

        if (!string.IsNullOrWhiteSpace(suggestion.Reply))
        {
            return new AssistantReply(suggestion.Reply, EngineerIntent.Unknown, true, true, Array.Empty<EngineerIntent>());
        }

        return new AssistantReply(deterministic.Answer, EngineerIntent.Unknown, false, false, Array.Empty<EngineerIntent>());
    }
}
