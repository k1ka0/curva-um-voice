using iRacingAssist.Core.Engineer;

namespace iRacingAssist.Core.Commands;

public sealed record RouteResult(EngineerIntent Intent, string Answer, bool Understood);

/// <summary>Liga texto falado/digitado ao engenheiro: frase -> intencao -> resposta.</summary>
public sealed class CommandRouter
{
    private readonly RaceEngineerService _engineer;

    public CommandRouter(RaceEngineerService engineer)
    {
        _engineer = engineer;
    }

    public RouteResult Route(string? text)
    {
        var intent = IntentParser.Parse(text);
        var answer = EngineerSpeech.Answer(intent, _engineer.State);
        return new RouteResult(intent, answer, intent != EngineerIntent.Unknown);
    }
}
