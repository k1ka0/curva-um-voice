namespace iRacingAssist.Core.Alerts;

public sealed record SpeechMessage(string Text, AlertSeverity Severity, DateTimeOffset CreatedAt);

/// <summary>
/// Fila do que o engenheiro vai falar por iniciativa propria. Critico fala na hora;
/// importante espera o piloto sair da freada/curva; informativo so quando ha silencio.
/// Mensagem velha demais perde a validade (nao faz sentido avisar "acabou o combustivel" depois).
/// </summary>
public sealed class SpeechScheduler
{
    private readonly List<SpeechMessage> _queue = new();
    private DateTimeOffset? _lastSpokenAt;
    private DateTimeOffset? _lastInfoAt;

    public TimeSpan MinimumGap { get; set; } = TimeSpan.FromSeconds(2.5);
    public TimeSpan InfoGap { get; set; } = TimeSpan.FromSeconds(10);
    public TimeSpan MessageTtl { get; set; } = TimeSpan.FromSeconds(25);

    public int PendingCount => _queue.Count;

    public void Enqueue(string text, AlertSeverity severity, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var message = new SpeechMessage(text.Trim(), severity, now);
        _queue.RemoveAll(m => m.Text == message.Text);
        _queue.Add(message);
        _queue.Sort((a, b) =>
        {
            var bySeverity = b.Severity.CompareTo(a.Severity);
            return bySeverity != 0 ? bySeverity : a.CreatedAt.CompareTo(b.CreatedAt);
        });
    }

    /// <summary>
    /// Devolve a proxima mensagem a falar, ou null. driverBusy = freando/curva ou piloto falando;
    /// synthesizerBusy = ainda tocando a fala anterior.
    /// </summary>
    public SpeechMessage? TryDequeue(DateTimeOffset now, bool driverBusy, bool synthesizerBusy,
        SpeechMode mode = SpeechMode.Normal, bool isStraight = false, bool criticalAllowedInMute = true)
    {
        if (_queue.Count == 0) return null;

        if (mode == SpeechMode.Mute)
        {
            // no silencio: descarta tudo o que nao e critico; critico fala na hora (se permitido)
            if (!criticalAllowedInMute)
            {
                _queue.Clear();
                return null;
            }

            _queue.RemoveAll(m => m.Severity != AlertSeverity.Critical);
            if (_queue.Count == 0) return null;
            if (synthesizerBusy) return null;
            if (_lastSpokenAt is { } lastMute && now - lastMute < MinimumGap) return null;
            return Take(_queue[0], now);
        }

        _queue.RemoveAll(m => m.Severity != AlertSeverity.Critical && now - m.CreatedAt > MessageTtl);
        if (_queue.Count == 0) return null;
        if (synthesizerBusy) return null;
        if (_lastSpokenAt is { } last && now - last < MinimumGap) return null;

        // "so nas retas": o que nao e critico espera a reta
        var busy = driverBusy || (mode == SpeechMode.StraightsOnly && !isStraight);

        foreach (var message in _queue)
        {
            if (message.Severity == AlertSeverity.Critical)
            {
                return Take(message, now);
            }

            if (message.Severity == AlertSeverity.Important)
            {
                if (!busy) return Take(message, now);
                continue;
            }

            if (busy || HasHigherPending()) continue;
            if (_lastInfoAt is { } lastInfo && now - lastInfo < InfoGap) continue;
            _lastInfoAt = now;
            return Take(message, now);
        }

        return null;
    }

    public void Clear()
    {
        _queue.Clear();
        _lastSpokenAt = null;
        _lastInfoAt = null;
    }

    private bool HasHigherPending()
    {
        foreach (var message in _queue)
        {
            if (message.Severity != AlertSeverity.Info) return true;
        }

        return false;
    }

    private SpeechMessage Take(SpeechMessage message, DateTimeOffset now)
    {
        _queue.Remove(message);
        _lastSpokenAt = now;
        return message;
    }
}
