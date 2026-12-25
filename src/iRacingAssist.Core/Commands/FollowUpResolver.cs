namespace iRacingAssist.Core.Commands;

/// <summary>
/// Memoria de contexto do hibrido (docs/010): depois de "quanto estou gastando?",
/// um "e para terminar?" curto continua a conversa sobre combustivel.
/// </summary>
public static class FollowUpResolver
{
    private static readonly (string Phrase, EngineerIntent Intent)[] FollowUps =
    {
        ("e para terminar", EngineerIntent.GetFuelToEnd),
        ("e pra terminar", EngineerIntent.GetFuelToEnd),
        ("para terminar", EngineerIntent.GetFuelToEnd),
        ("e para o fim", EngineerIntent.GetFuelToEnd),
        ("e ate o fim", EngineerIntent.GetFuelToEnd),
        ("e ate o final", EngineerIntent.GetFuelToEnd),
        ("quanto falta para terminar", EngineerIntent.GetFuelToEnd),
        ("e consigo terminar", EngineerIntent.CanFinishRace),
        ("consigo terminar", EngineerIntent.CanFinishRace),
        ("da para terminar", EngineerIntent.CanFinishRace),
        ("e quantas voltas", EngineerIntent.GetAutonomy),
        ("e a autonomia", EngineerIntent.GetAutonomy),
        ("e o consumo", EngineerIntent.GetConsumption),
        ("e a posicao", EngineerIntent.GetPosition),
        ("e a melhor volta", EngineerIntent.GetLapTimes),
        ("e o pit", EngineerIntent.GetBoxStatus),
        ("e o box", EngineerIntent.GetBoxStatus),
        ("e a economia", EngineerIntent.FuelSaving),
        ("e a volta ideal", EngineerIntent.IdealLap),
    };

    /// <summary>Só resolve frases curtas (até 6 palavras) e só depois de uma intenção conhecida.</summary>
    public static EngineerIntent? TryResolve(string? text, EngineerIntent lastIntent)
    {
        if (lastIntent == EngineerIntent.Unknown) return null;
        var normalized = IntentParser.Normalize(text);
        if (normalized.Length == 0) return null;
        if (normalized.Split(' ').Length > 6) return null;

        foreach (var (phrase, intent) in FollowUps)
        {
            if (normalized.Contains(phrase, StringComparison.Ordinal))
            {
                // "e para terminar" só faz sentido se o assunto vinha de combustivel/voltas
                if (intent is EngineerIntent.GetFuelToEnd or EngineerIntent.CanFinishRace or EngineerIntent.GetAutonomy or EngineerIntent.FuelSaving
                    && lastIntent is not (EngineerIntent.GetFuelLevel or EngineerIntent.GetConsumption or EngineerIntent.GetAutonomy
                        or EngineerIntent.FuelSaving or EngineerIntent.GetFuelToEnd or EngineerIntent.CanFinishRace or EngineerIntent.GetSessionReport
                        or EngineerIntent.GetFuelHistory or EngineerIntent.IdealLap or EngineerIntent.GetLapTimes))
                {
                    return null;
                }

                return intent;
            }
        }

        return null;
    }
}
