using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Alerts;

/// <summary>
/// Avalia se o trecho da pista e "calmo" para o engenheiro falar uma resposta direta quando o
/// piloto esta no silencio ou no "so nas retas": reta confirmada ou fora de freada/curva forte;
/// fora da pista/box tambem conta como calmo.
/// </summary>
public static class SpeechMoment
{
    /// <summary>Freio &lt; 0,15, carga lateral &lt; 9 m/s2 e volante &lt;= 0,20 rad (numa reta ou curva leve).</summary>
    public static bool IsCalm(TelemetrySnapshot s)
    {
        if (s.Mode == SourceMode.Disconnected) return false;
        if (!s.OnTrack || s.OnPitRoad || s.InGarage) return true;
        return (s.Brake ?? 0) < 0.15
            && Math.Abs(s.LatAccel ?? 0) < 9.0
            && Math.Abs(s.SteeringRad ?? 1.0) <= 0.20;
    }

    /// <summary>Pode falar agora? Normal = sempre; Mute/"so nas retas" = reta ou trecho calmo.</summary>
    public static bool IsGoodMoment(TelemetrySnapshot s, SpeechMode mode, bool isStraight) =>
        mode == SpeechMode.Normal || isStraight || IsCalm(s);
}

/// <summary>
/// Porteiro das respostas diretas (perguntas do piloto): no modo silencioso ou "so nas retas",
/// se o carro esta em freada/curva forte, a resposta e guardada e falada assim que o trecho
/// ficar calmo ou o carro entrar numa reta; se demorar mais que MaxDefer, fala de qualquer jeito.
/// </summary>
public sealed class CalmSpeechGate
{
    public TimeSpan MaxDefer { get; set; } = TimeSpan.FromSeconds(8);

    private string? _pending;
    private DateTimeOffset _pendingAt;

    public bool HasPending => _pending is not null;
    public string? PendingText => _pending;

    /// <summary>Tenta falar agora; se nao for momento bom, guarda para o proximo trecho calmo/reta.</summary>
    public bool Offer(string text, TelemetrySnapshot s, SpeechMode mode, bool isStraight, DateTimeOffset now, out string? speakNow)
    {
        speakNow = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (SpeechMoment.IsGoodMoment(s, mode, isStraight))
        {
            _pending = null;
            speakNow = text;
            return true;
        }

        _pending = text;
        _pendingAt = now;
        return false;
    }

    /// <summary>Reavalia a resposta guardada; devolve o texto quando for hora de falar (senao null).</summary>
    public string? Ready(TelemetrySnapshot s, bool isStraight, DateTimeOffset now)
    {
        if (_pending is null) return null;
        if (isStraight || SpeechMoment.IsCalm(s) || now - _pendingAt >= MaxDefer)
        {
            var text = _pending;
            _pending = null;
            return text;
        }

        return null;
    }

    public void Clear() => _pending = null;
}
