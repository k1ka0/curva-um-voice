using iRacingAssist.Core.Coaching;
using iRacingAssist.Core.Engineer;

namespace iRacingAssist.Core.Commands;

public sealed record RouteResult(EngineerIntent Intent, string Answer, bool Understood, CommandFeedback? Feedback = null);

/// <summary>
/// Liga o texto falado/digitado ao engenheiro:
/// 1) pergunta operacional -> IntentParser -> EngineerSpeech;
/// 2) comando de box/chat -> CarCommandParser -> PitCommandDispatcher (valida, envia, confirma).
/// </summary>
public sealed class CommandRouter
{
    private readonly RaceEngineerService _engineer;
    private readonly PitCommandDispatcher? _dispatcher;

    public CommandRouter(RaceEngineerService engineer, PitCommandDispatcher? dispatcher = null)
    {
        _engineer = engineer;
        _dispatcher = dispatcher;
    }

    /// <summary>Ultima intencao entendida: base do encadeamento "e para terminar?".</summary>
    public EngineerIntent LastIntent { get; private set; } = EngineerIntent.Unknown;

    /// <summary>Resposta para uma intencao ja resolvida (usado tambem pelo caminho da IA).</summary>
    public RouteResult AnswerIntent(EngineerIntent intent)
    {
        if (intent == EngineerIntent.Unknown)
        {
            return new RouteResult(intent, EngineerSpeech.Answer(intent, _engineer.State), false);
        }

        LastIntent = intent;
        return new RouteResult(intent, EngineerSpeech.Answer(intent, _engineer.State), true);
    }

    public RouteResult Route(string? text)
    {
        // frase composta: "coloca 30 litros e não troca os pneus" -> cada parte precisa ser entendida
        // isoladamente; so executa depois de confirmar que todas passam (sem executar duas vezes).
        var parts = SplitCompound(text);
        if (parts.Count > 1 && parts.All(LooksUnderstood))
        {
            var results = parts.Select(RouteSingle).ToList();
            var answer = string.Join(" ", results.Select(r => r.Answer).Distinct());
            return new RouteResult(results[0].Intent, answer, true, results[^1].Feedback);
        }

        return RouteSingle(text);
    }

    private static readonly System.Text.RegularExpressions.Regex CompoundSplit =
        new(@"\s+e\s+|\s*;\s*", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    private static List<string> SplitCompound(string? text)
    {
        var trimmed = (text ?? "").Trim();
        if (trimmed.Length == 0) return new List<string>();
        if (trimmed.Split(' ').Length > 16) return new List<string> { trimmed };

        var parts = CompoundSplit.Split(trimmed).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        return parts.Count is > 1 and <= 3 ? parts : new List<string> { trimmed };
    }

    private bool LooksUnderstood(string part)
    {
        if (IntentParser.Parse(part) != EngineerIntent.Unknown) return true;
        if (FollowUpResolver.TryResolve(part, LastIntent) is not null) return true;
        return _dispatcher is not null && CarCommandParser.TryParse(part, out _);
    }

    private RouteResult RouteSingle(string? text)
    {
        var intent = IntentParser.Parse(text);
        if (intent == EngineerIntent.Unknown)
        {
            intent = FollowUpResolver.TryResolve(text, LastIntent) ?? EngineerIntent.Unknown;
        }

        if (intent != EngineerIntent.Unknown)
        {
            LastIntent = intent;
            var answer = intent == EngineerIntent.AskCorner
                ? CornerQuery.TryParseCorner(text, out var corner)
                    ? EngineerSpeech.AnswerCorner(_engineer.State, corner)
                    : "Não entendi qual curva. Diga, por exemplo: o que eu faço na curva 4."
                : EngineerSpeech.Answer(intent, _engineer.State);
            return new RouteResult(intent, answer, true);
        }

        if (_dispatcher is not null && CarCommandParser.TryParse(text, out var request))
        {
            var feedback = _dispatcher.Execute(request);
            var intentKind = request.IsChat ? EngineerIntent.ChatCommand : EngineerIntent.CarCommand;
            return new RouteResult(intentKind, feedback.Message, true, feedback);
        }

        return new RouteResult(EngineerIntent.Unknown, EngineerSpeech.Answer(EngineerIntent.Unknown, _engineer.State), false);
    }
}
