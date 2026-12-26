using iRacingAssist.Core.Alerts;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Race;

/// <summary>
/// Spotter no estilo Crew Chief: avisa carro ao lado (CarLeftRight da SDK) e perigos à frente
/// (carro parado, lento ou fora da pista), estimando a velocidade dos outros carros pela
/// variação de LapDistPct entre leituras. Histerese e cooldown para não falar repetido.
/// Usa somente leitura da telemetria pública do SDK.
/// </summary>
public sealed class Spotter
{
    public static readonly TimeSpan SideCooldown = TimeSpan.FromSeconds(2.5);
    public static readonly TimeSpan HazardCooldown = TimeSpan.FromSeconds(12);

    /// <summary>Distância à frente em que o spotter olha para carro parado/lento/fora da pista (m).</summary>
    public double HazardRangeMeters { get; set; } = 350;

    public double SlowKmh { get; set; } = 45;
    public double StoppedKmh { get; set; } = 10;

    private readonly Dictionary<string, DateTimeOffset> _lastEmit = new(StringComparer.Ordinal);
    private readonly Dictionary<int, (double Pct, DateTimeOffset At)> _previous = new();
    private int _lastLeftRight = -1;
    private DateTimeOffset _lastSideAt = DateTimeOffset.MinValue;

    public void Reset()
    {
        _lastEmit.Clear();
        _previous.Clear();
        _lastLeftRight = -1;
        _lastSideAt = DateTimeOffset.MinValue;
    }

    public IReadOnlyList<RaceAlert> Evaluate(RaceEngineerState state, DateTimeOffset now)
    {
        var alerts = new List<RaceAlert>();
        var s = state.Telemetry;
        if (s.Mode == SourceMode.Disconnected) return alerts;
        if (!s.OnTrack || s.OnPitRoad || s.InGarage)
        {
            _lastLeftRight = -1;
            _previous.Clear();
            return alerts;
        }

        EvaluateSides(s, alerts, now);
        EvaluateHazards(s, alerts, now);
        return alerts;
    }

    private void EvaluateSides(TelemetrySnapshot s, List<RaceAlert> alerts, DateTimeOffset now)
    {
        if (s.CarLeftRight is not int lr || lr <= 0) return;
        if (_lastLeftRight >= 0 && lr != _lastLeftRight)
        {
            // mudou o estado: se o cooldown ainda nao venceu, segura o aviso (tenta de novo na proxima leitura)
            if (now - _lastSideAt < SideCooldown) return;

            var cleared = _lastLeftRight is 2 or 3 or 4 or 5 or 6;
            string? text = lr switch
            {
                2 => "Carro à esquerda.",
                3 => "Carro à direita.",
                4 => "Carro dos dois lados!",
                5 => "Dois carros à esquerda.",
                6 => "Dois carros à direita.",
                1 when cleared => "Tudo limpo.",
                _ => null,
            };
            if (text is not null)
            {
                var severity = lr == 1 ? AlertSeverity.Info : AlertSeverity.Critical;
                alerts.Add(new RaceAlert("spotter.side." + lr, severity, text));
                _lastSideAt = now;
            }
        }

        _lastLeftRight = lr;
    }

    private void EvaluateHazards(TelemetrySnapshot s, List<RaceAlert> alerts, DateTimeOffset now)
    {
        if (s.CarIdxLapDistPct is not { Length: > 0 } pct || s.TrackLengthKm is not > 0.1 || s.LapDistPct is not { } myPct) return;
        var playerIdx = s.PlayerCarIdx ?? 0;
        var trackMeters = s.TrackLengthKm.Value * 1000.0;

        for (var i = 0; i < pct.Length; i++)
        {
            if (i == playerIdx) continue;
            var surface = s.CarIdxTrackSurface is { } ts && i < ts.Length ? ts[i] : -1;
            if (surface < 0) continue;
            var onPit = s.CarIdxOnPitRoad is { } pr && i < pr.Length && pr[i];
            if (onPit) continue;

            var dPct = pct[i] - myPct;
            if (dPct < 0) dPct += 1;
            var meters = dPct * trackMeters;

            // velocidade estimada do outro carro (pct/s) com base na leitura anterior dele
            double? kmh = null;
            if (_previous.TryGetValue(i, out var prev))
            {
                var dt = (now - prev.At).TotalSeconds;
                if (dt >= 0.2)
                {
                    var dp = pct[i] - prev.Pct;
                    if (dp < -0.5) dp += 1;
                    if (dp > 0.5) dp -= 1;
                    kmh = dp * trackMeters / dt * 3.6;
                }
            }

            Remember(i, pct[i], now);

            if (meters <= 1.0 || meters > HazardRangeMeters) continue;

            var dist = Math.Max(5, (int)Math.Round(meters / 5.0) * 5);
            string? text = null;
            var severity = AlertSeverity.Important;
            if (surface == 0)
            {
                text = $"Carro fora da pista à frente, {dist} metros.";
            }
            else if (kmh is { } v && v < StoppedKmh)
            {
                text = $"Carro parado à frente, {dist} metros!";
                severity = AlertSeverity.Critical;
            }
            else if (kmh is { } slow && slow < SlowKmh && s.SpeedKmh is { } mySpeed && mySpeed > slow + 15)
            {
                text = $"Carro lento à frente, {dist} metros.";
            }

            if (text is not null) TryEmit(alerts, "spotter.hazard." + i, severity, text, now, HazardCooldown);
        }
    }

    private void Remember(int carIdx, double pct, DateTimeOffset now)
    {
        if (_previous.TryGetValue(carIdx, out var prev) && (now - prev.At).TotalSeconds < 0.2) return;
        _previous[carIdx] = (pct, now);
    }

    private bool TryEmit(List<RaceAlert> alerts, string key, AlertSeverity severity, string text, DateTimeOffset now, TimeSpan cooldown)
    {
        if (_lastEmit.TryGetValue(key, out var last) && now - last < cooldown) return false;
        _lastEmit[key] = now;
        alerts.Add(new RaceAlert(key, severity, text));
        return true;
    }
}
