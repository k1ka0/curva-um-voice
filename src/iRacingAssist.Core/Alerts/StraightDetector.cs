using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Alerts;

/// <summary>
/// Detecta linha reta para o modo "fala so nas retas": volante quase reto + acelerador cheio +
/// velocidade alta mantidos por um tempo minimo, com histerese para nao piscar em qualquer reta.
/// Nao vale na rua de box, garagem ou fora da pista.
/// </summary>
public sealed class StraightDetector
{
    /// <summary>Volante maximo (radianos) para ENTRAR em "reta" (0,06 rad ~ 3,4 graus).</summary>
    public double MaxSteerToEnter { get; set; } = 0.06;

    /// <summary>Volante maximo para PERMANECER em "reta" (histerese).</summary>
    public double MaxSteerToStay { get; set; } = 0.11;

    public double MinThrottleToEnter { get; set; } = 0.85;
    public double MinThrottleToStay { get; set; } = 0.60;
    public double MinSpeedKmh { get; set; } = 100;

    /// <summary>Quanto tempo reto/cheio precisa durar para valer como reta.</summary>
    public TimeSpan HoldToEnter { get; set; } = TimeSpan.FromSeconds(1.0);

    private DateTimeOffset? _candidateSince;
    private bool _isStraight;

    public bool IsStraight => _isStraight;

    public void Reset()
    {
        _candidateSince = null;
        _isStraight = false;
    }

    public bool Update(TelemetrySnapshot s, DateTimeOffset now)
    {
        if (s.Mode == SourceMode.Disconnected || !s.OnTrack || s.OnPitRoad || s.InGarage)
        {
            Reset();
            return false;
        }

        var steering = Math.Abs(s.SteeringRad ?? 1.0);
        var throttle = s.Throttle ?? 0;
        var speed = s.SpeedKmh ?? 0;

        if (_isStraight)
        {
            if (steering > MaxSteerToStay || throttle < MinThrottleToStay || speed < MinSpeedKmh)
            {
                Reset();
            }

            return _isStraight;
        }

        if (steering <= MaxSteerToEnter && throttle >= MinThrottleToEnter && speed >= MinSpeedKmh)
        {
            _candidateSince ??= now;
            if (now - _candidateSince.Value >= HoldToEnter) _isStraight = true;
        }
        else
        {
            _candidateSince = null;
        }

        return _isStraight;
    }
}
