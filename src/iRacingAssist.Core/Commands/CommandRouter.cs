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

    public RouteResult Route(string? text)
    {
        var intent = IntentParser.Parse(text);
        if (intent != EngineerIntent.Unknown)
        {
            var answer = EngineerSpeech.Answer(intent, _engineer.State);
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
