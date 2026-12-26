using System.Globalization;
using iRacingAssist.Core.Alerts;
using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Formatting;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Coaching;

/// <summary>
/// Coach automatico do treino/teste: se o piloto repete o mesmo tipo de erro numa curva nas
/// duas ultimas voltas (em relacao a melhor volta da sessao), avisa uma vez, com o numero e o
/// tamanho do erro. Em corrida e classificacao nao fala sozinho (so quando perguntarem).
/// Ignora curvas que o piloto pediu para nao corrigir ("essa curva e meu jeito").
/// </summary>
public sealed class PracticeCoach
{
    private static readonly CultureInfo PtBr = RaceFormat.PtBr;

    private string _sessionKey = "";
    private readonly HashSet<string> _announced = new(StringComparer.Ordinal);

    /// <summary>Fator minimo do erro para contar como repetido (ex.: > 12 m de freada antecipada).</summary>
    public double MinBrakeEarlierMeters { get; set; } = 12;
    public double MinApexLossKmh { get; set; } = 4;
    public double MinExitLossKmh { get; set; } = 4;
    public double MinTimeLossSec { get; set; } = 0.03;

    public void Reset()
    {
        _sessionKey = "";
        _announced.Clear();
    }

    public IReadOnlyList<RaceAlert> Evaluate(RaceEngineerState state, DateTimeOffset now, IReadOnlySet<int>? mutedCorners = null)
    {
        var alerts = new List<RaceAlert>();
        var t = state.Telemetry;
        if (t.Mode == SourceMode.Disconnected) return alerts;
        if (t.SessionKind is not (SessionKind.Practice or SessionKind.Test)) return alerts;

        var key = $"{t.TrackName}|{t.CarName}|{t.SessionType}";
        if (!string.Equals(_sessionKey, key, StringComparison.Ordinal))
        {
            _sessionKey = key;
            _announced.Clear();
        }

        var reference = CornerCoach.ReferenceLap(state.Laps);
        if (reference is null) return alerts;
        var recent = state.Laps
            .Where(l => l.Valid && l.LapTimeSec > 0 && l.Corners.Length > 0 && !ReferenceEquals(l, reference))
            .OrderBy(l => l.LapNumber)
            .ToList();
        if (recent.Count < 2) return alerts;

        var last = recent[^1];
        var prev = recent[^2];
        var cmpLast = CornerAnalyzer.Compare(reference, last).ToDictionary(d => d.CornerIndex);
        var cmpPrev = CornerAnalyzer.Compare(reference, prev).ToDictionary(d => d.CornerIndex);

        foreach (var (corner, a) in cmpLast)
        {
            if (mutedCorners is not null && mutedCorners.Contains(corner)) continue;
            if (!a.Matched || a.Lap is null) continue;
            if (!cmpPrev.TryGetValue(corner, out var b) || !b.Matched || b.Lap is null) continue;

            string? kind = null;
            double avg = 0;
            string text = "";
            if (a.DeltaBrakeStartMeters <= -MinBrakeEarlierMeters && b.DeltaBrakeStartMeters <= -MinBrakeEarlierMeters &&
                a.DeltaTimeSec > MinTimeLossSec && b.DeltaTimeSec > MinTimeLossSec)
            {
                kind = "brake";
                avg = (Math.Abs(a.DeltaBrakeStartMeters) + Math.Abs(b.DeltaBrakeStartMeters)) / 2.0;
                var lost = (a.DeltaTimeSec + b.DeltaTimeSec) / 2.0;
                text = $"Você vem errando a freada da curva {corner}: nas duas últimas voltas freou cerca de {avg.ToString("0", PtBr)} metros antes da sua melhor volta e perdeu {lost.ToString("0.00", PtBr)} s por volta. Tente frear mais tarde nessa curva.";
            }
            else if (a.DeltaApexKmh <= -MinApexLossKmh && b.DeltaApexKmh <= -MinApexLossKmh &&
                     a.DeltaTimeSec > MinTimeLossSec && b.DeltaTimeSec > MinTimeLossSec)
            {
                kind = "apex";
                avg = (Math.Abs(a.DeltaApexKmh) + Math.Abs(b.DeltaApexKmh)) / 2.0;
                var lost = (a.DeltaTimeSec + b.DeltaTimeSec) / 2.0;
                text = $"Você vem passando devagar no ápice da curva {corner}: nas duas últimas voltas chegou cerca de {avg.ToString("0", PtBr)} km/h mais lento que na sua melhor e perdeu {lost.ToString("0.00", PtBr)} s. Procure abrir o ápice mais cedo.";
            }
            else if (a.DeltaExitKmh <= -MinExitLossKmh && b.DeltaExitKmh <= -MinExitLossKmh &&
                     a.DeltaTimeSec > MinTimeLossSec && b.DeltaTimeSec > MinTimeLossSec)
            {
                kind = "exit";
                avg = (Math.Abs(a.DeltaExitKmh) + Math.Abs(b.DeltaExitKmh)) / 2.0;
                text = $"Você vem saindo lento da curva {corner}: nas duas últimas voltas saiu cerca de {avg.ToString("0", PtBr)} km/h mais devagar que na sua melhor volta. Tente acelerar mais cedo na saída.";
            }

            if (kind is null) continue;
            if (!_announced.Add($"{corner}:{kind}")) continue;
            alerts.Add(new RaceAlert($"coach.repeat.{kind}.{corner}", AlertSeverity.Important, text));
        }

        return alerts;
    }
}
