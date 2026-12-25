using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Strategy;

/// <summary>Resposta do piloto à oferta do plano.</summary>
public enum PlanAnswer
{
    Unrelated,
    Yes,
    No,
}

/// <summary>
/// Decide quando oferecer o plano de corrida por voz (uma vez por sessão, com a corrida já
/// em andamento e plano disponível) e interpreta o "sim/não" da resposta.
/// </summary>
public sealed class PlanOfferCoordinator
{
    private string _sessionKey = "";
    private bool _offered;

    public bool Offered => _offered;

    public bool ShouldOffer(TelemetrySnapshot s, RacePlan plan)
    {
        if (s.Mode == SourceMode.Disconnected) return false;
        if (!string.Equals(_sessionKey, Key(s), StringComparison.Ordinal))
        {
            _sessionKey = Key(s);
            _offered = false;
        }

        if (_offered) return false;
        if (s.SessionKind != SessionKind.Race) return false;
        if (!s.OnTrack || s.OnPitRoad) return false;
        if ((s.Lap ?? 0) < 2) return false;
        return plan.Available;
    }

    public void MarkOffered() => _offered = true;

    private static string Key(TelemetrySnapshot s) => $"{s.TrackName}|{s.CarName}|{s.SessionType}";

    private static readonly string[] NoWords = { "nao", "depois", "dispensa", "nem", "deixa", "cancela", "negativo" };
    private static readonly string[] YesWords = { "sim", "quero", "pode", "manda", "claro", "bora", "fala", "conta", "isso", "ok", "beleza", "vai", "ouve", "mostra", "afirmativo" };

    public static PlanAnswer InterpretAnswer(string? text)
    {
        var normalized = IntentParser.Normalize(text);
        if (normalized.Length == 0) return PlanAnswer.Unrelated;
        var tokens = normalized.Split(new[] { ' ', ',', '.', '!', '?', ';', ':' }, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return PlanAnswer.Unrelated;

        // negativa tem prioridade ("nao quero", "agora nao", "depois")
        if (tokens.Any(t => NoWords.Contains(t))) return PlanAnswer.No;
        if (tokens.Any(t => YesWords.Contains(t))) return PlanAnswer.Yes;
        return PlanAnswer.Unrelated;
    }
}
