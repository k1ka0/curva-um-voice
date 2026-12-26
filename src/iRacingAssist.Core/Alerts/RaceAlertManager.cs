using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Race;
using iRacingAssist.Core.Formatting;
using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Alerts;

/// <summary>
/// Alertas automaticos (docs/011): combustivel, bandeiras, clima, avisos do motor e posicao.
/// Cada regra dispara na transicao (borda de subida) e tem cooldown; nada repete a cada leitura.
/// </summary>
public sealed class RaceAlertManager
{
    private const uint YellowMask = FlagNames.Yellow | FlagNames.Caution | FlagNames.YellowWaving;
    private static readonly TimeSpan FlagCooldown = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan WeatherCooldown = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan PositionCooldown = TimeSpan.FromSeconds(45);

    private readonly Dictionary<string, DateTimeOffset> _lastEmitted = new(StringComparer.Ordinal);
    private uint _previousFlags;
    private bool _flagsInit;
    private int _previousWarnings;
    private bool _warningsInit;
    private int? _previousWetness;
    private bool? _wasRaining;
    private double? _dryLapSec;
    private double? _wetLapSec;
    private int? _lastAutonomyStep;
    private bool _shortfallAnnounced;
    private int? _lastPosition;
    private DateTimeOffset? _positionSince;
    private int? _announcedPosition;
    private int? _lastLapAnnounced;
    private int? _lastIncidentCount;
    private bool _incidentHalfAnnounced;
    private double? _lastRepairMandatory;
    private double? _lastOptRepair;
    private double? _lastTow;
    private readonly Spotter _spotter = new();

    /// <summary>Spotter por voz (carro ao lado / perigo à frente) — ligado por padrao; Configuracao pode desligar.</summary>
    public bool SpotterEnabled { get; set; } = true;

    /// <summary>Segundos que uma nova posicao precisa se manter antes de ser anunciada.</summary>
    public int PositionConfirmSeconds { get; set; } = 8;

    public IReadOnlyList<RaceAlert> Evaluate(RaceEngineerState state, DateTimeOffset now)
    {
        var alerts = new List<RaceAlert>();
        var t = state.Telemetry;
        if (t.Mode == SourceMode.Disconnected) return alerts;

        EvaluateFlags(t, alerts, now);
        EvaluateEngine(t, alerts, now);
        EvaluateWeather(state, alerts, now);
        EvaluateFuel(state, alerts, now);
        EvaluatePosition(t, alerts, now);
        EvaluateLastLap(t, alerts);
        EvaluateIncidents(t, alerts, now);
        EvaluateRepair(t, alerts, now);
        if (SpotterEnabled) alerts.AddRange(_spotter.Evaluate(state, now));
        return alerts;
    }

    public void Reset()
    {
        _lastEmitted.Clear();
        _previousFlags = 0;
        _flagsInit = false;
        _previousWarnings = 0;
        _warningsInit = false;
        _previousWetness = null;
        _wasRaining = null;
        _lastAutonomyStep = null;
        _shortfallAnnounced = false;
        _lastIncidentCount = null;
        _incidentHalfAnnounced = false;
        _lastRepairMandatory = null;
        _lastOptRepair = null;
        _lastTow = null;
        _spotter.Reset();
        _lastPosition = null;
        _positionSince = null;
        _announcedPosition = null;
        _lastLapAnnounced = null;
    }

    private bool TryEmit(List<RaceAlert> alerts, string key, AlertSeverity severity, string text, DateTimeOffset now, TimeSpan cooldown)
    {
        if (_lastEmitted.TryGetValue(key, out var last) && now - last < cooldown) return false;
        _lastEmitted[key] = now;
        alerts.Add(new RaceAlert(key, severity, text));
        return true;
    }

    private void EvaluateFlags(TelemetrySnapshot t, List<RaceAlert> alerts, DateTimeOffset now)
    {
        var flags = t.Flags;
        if (_flagsInit)
        {
            var wasYellow = (_previousFlags & YellowMask) != 0;
            var isYellow = (flags & YellowMask) != 0;
            if (!wasYellow && isYellow)
            {
                TryEmit(alerts, "flag.yellow", AlertSeverity.Important, "Bandeira amarela. Reduza e fique atento.", now, FlagCooldown);
            }

            if ((_previousFlags & FlagNames.Blue) == 0 && (flags & FlagNames.Blue) != 0)
            {
                TryEmit(alerts, "flag.blue", AlertSeverity.Important, "Bandeira azul. Deixe passar o carro mais rápido.", now, FlagCooldown);
            }

            if ((_previousFlags & FlagNames.Black) == 0 && (flags & FlagNames.Black) != 0)
            {
                TryEmit(alerts, "flag.black", AlertSeverity.Critical, "Bandeira preta. Você precisa entrar no box.", now, FlagCooldown);
            }

            if ((_previousFlags & FlagNames.Red) == 0 && (flags & FlagNames.Red) != 0)
            {
                TryEmit(alerts, "flag.red", AlertSeverity.Critical, "Bandeira vermelha. Sessão paralisada.", now, FlagCooldown);
            }

            if ((_previousFlags & FlagNames.Checkered) == 0 && (flags & FlagNames.Checkered) != 0)
            {
                TryEmit(alerts, "flag.checkered", AlertSeverity.Critical, "Bandeira quadriculada. Fim de prova.", now, FlagCooldown);
            }

            if ((_previousFlags & FlagNames.Debris) == 0 && (flags & FlagNames.Debris) != 0)
            {
                TryEmit(alerts, "flag.debris", AlertSeverity.Info, "Detritos na pista. Cuidado nas retas.", now, FlagCooldown);
            }
        }

        _previousFlags = flags;
        _flagsInit = true;
    }

    private void EvaluateEngine(TelemetrySnapshot t, List<RaceAlert> alerts, DateTimeOffset now)
    {
        var current = t.EngineWarnings ?? 0;
        var before = _warningsInit ? _previousWarnings : 0;
        var added = current & ~before;
        if (added != 0)
        {
            if ((added & 0x04) != 0) TryEmit(alerts, "engine.oilpressure", AlertSeverity.Critical, "Pressão de óleo baixa! Cuidado com o motor.", now, FlagCooldown);
            if ((added & 0x08) != 0) TryEmit(alerts, "engine.stalled", AlertSeverity.Critical, "Motor apagado.", now, FlagCooldown);
            if ((added & 0x01) != 0) TryEmit(alerts, "engine.watertemp", AlertSeverity.Important, "Temperatura da água alta.", now, FlagCooldown);
            if ((added & 0x40) != 0) TryEmit(alerts, "engine.oiltemp", AlertSeverity.Important, "Temperatura do óleo alta.", now, FlagCooldown);
            if ((added & 0x02) != 0) TryEmit(alerts, "engine.fuelpressure", AlertSeverity.Important, "Pressão de combustível baixa.", now, FlagCooldown);
            if ((added & 0x80) != 0) TryEmit(alerts, "engine.mandrepair", AlertSeverity.Important, "Reparo obrigatório: o carro precisa entrar no box.", now, FlagCooldown);
            if ((added & 0x100) != 0) TryEmit(alerts, "engine.optrepair", AlertSeverity.Info, "Há um reparo opcional disponível no box.", now, FlagCooldown);
        }

        _previousWarnings = current;
        _warningsInit = true;
    }

    private void EvaluateIncidents(TelemetrySnapshot t, List<RaceAlert> alerts, DateTimeOffset now)
    {
        if (t.IncidentCount is not { } count) return;
        var increased = _lastIncidentCount is { } before && count > before;
        _lastIncidentCount = count;
        if (t.IncidentLimit is not { } limit || limit <= 0)
        {
            _incidentHalfAnnounced = false;
            return;
        }

        var remaining = limit - count;
        if (remaining <= 0)
        {
            if (increased) TryEmit(alerts, "incident.limit", AlertSeverity.Critical, $"Você atingiu o limite de incidentes: {count} de {limit}.", now, TimeSpan.FromSeconds(15));
            _incidentHalfAnnounced = true;
            return;
        }

        if (remaining <= 2)
        {
            _incidentHalfAnnounced = true;
            if (increased) TryEmit(alerts, "incident.limit", AlertSeverity.Critical, $"Atenção: {count} de {limit} incidentes. {(remaining == 1 ? "Mais um" : "Mais dois")} e você é punido.", now, TimeSpan.FromSeconds(15));
            return;
        }

        if (count >= limit / 2 && !_incidentHalfAnnounced)
        {
            _incidentHalfAnnounced = true;
            TryEmit(alerts, "incident.half", AlertSeverity.Important, $"Você chegou à metade do limite de incidentes: {count} de {limit}.", now, TimeSpan.FromSeconds(120));
        }
        else if (count < limit / 2)
        {
            _incidentHalfAnnounced = false;
        }
    }

    private void EvaluateRepair(TelemetrySnapshot t, List<RaceAlert> alerts, DateTimeOffset now)
    {
        if (t.TowTimeSec is { } tow && tow > 0.5 && (_lastTow is null || _lastTow <= 0.5))
        {
            TryEmit(alerts, "tow", AlertSeverity.Important, $"Guincho a caminho: {Math.Ceiling(tow)} segundos.", now, TimeSpan.FromSeconds(30));
        }

        _lastTow = t.TowTimeSec;

        var mandatory = t.PitRepairLeftSec ?? 0;
        var optional = t.PitOptRepairLeftSec ?? 0;
        if (mandatory > 0.5 || optional > 0.5)
        {
            var grew = mandatory > (_lastRepairMandatory ?? 0) + 1.0;
            var isNew = (_lastRepairMandatory ?? 0) <= 0.5 && (_lastOptRepair ?? 0) <= 0.5;
            if (grew || isNew)
            {
                var parts = new List<string>();
                if (mandatory > 0.5) parts.Add($"reparo obrigatório de {Math.Ceiling(mandatory)} segundos");
                if (optional > 0.5) parts.Add($"reparo opcional de {Math.Ceiling(optional)} segundos");
                TryEmit(alerts, "repair", AlertSeverity.Important, "No box: " + string.Join(" e ", parts) + ".", now, TimeSpan.FromSeconds(20));
            }
        }

        _lastRepairMandatory = mandatory;
        _lastOptRepair = optional;
    }

    private void EvaluateWeather(RaceEngineerState state, List<RaceAlert> alerts, DateTimeOffset now)
    {
        var t = state.Telemetry;
        var lapSec = t.LapLastSec is > 10 and < 900 ? t.LapLastSec : (double?)null;

        if (t.TrackWetness is { } wetness)
        {
            if (wetness < 3 && lapSec is { } dry) _dryLapSec = dry;
            if (wetness >= 3 && lapSec is { } wet) _wetLapSec = wet;

            if (_previousWetness is { } before)
            {
                var wasWet = before >= 3;
                var isWet = wetness >= 3;
                if (!wasWet && isWet)
                {
                    TryEmit(alerts, "weather", AlertSeverity.Important, RainArrivedText(state, lapSec), now, WeatherCooldown);
                }
                else if (wasWet && !isWet)
                {
                    TryEmit(alerts, "weather", AlertSeverity.Info, TrackDryingText(state, lapSec), now, WeatherCooldown);
                }
            }

            _previousWetness = wetness;
        }

        if (t.Precipitation is { } rain)
        {
            var raining = rain > 0.05;
            if (_wasRaining is { } wasRaining && wasRaining != raining)
            {
                TryEmit(alerts, "weather", raining ? AlertSeverity.Important : AlertSeverity.Info,
                    raining ? "Está chovendo." : "A chuva parou.", now, WeatherCooldown);
            }

            _wasRaining = raining;
        }
    }

    private static string LapClock(double sec) => $"{(int)sec / 60}:{(int)sec % 60:00}";

    private string RainArrivedText(RaceEngineerState state, double? lapSec)
    {
        var parts = new List<string> { "A pista está molhada." };
        if (lapSec is { } wet && _dryLapSec is { } dry && wet - dry >= 1.0)
        {
            parts.Add($"Sua volta caiu de {LapClock(dry)} para {LapClock(wet)} ({(int)Math.Round(wet - dry)} s mais lenta).");
        }

        if (state.Fuel.AutonomyLaps is { } autonomy && autonomy > 0)
        {
            parts.Add($"Com o tanque atual você faz cerca de {(int)Math.Floor(autonomy)} voltas.");
        }

        parts.Add(state.Plan.Available && state.Plan.NextStopWindowFromLap is { } from && state.Plan.NextStopWindowToLap is { } to
            ? $"Sua parada prevista é entre as voltas {from} e {to} — marque pneu de chuva."
            : "Se puder, coloque pneu de chuva no próximo pit.");
        return string.Join(" ", parts);
    }

    private string TrackDryingText(RaceEngineerState state, double? lapSec)
    {
        var parts = new List<string> { "A pista está secando." };
        if (lapSec is { } dry && _wetLapSec is { } wet && wet - dry >= 1.0)
        {
            parts.Add($"Sua volta voltou para {LapClock(dry)}.");
        }

        if (state.Plan.Available && state.Plan.NextStopWindowFromLap is { } from && state.Plan.NextStopWindowToLap is { } to)
        {
            parts.Add($"Faltam {state.Plan.LapsRemaining} voltas; sua próxima parada é entre as voltas {from} e {to} — pode voltar para pneu seco.");
        }
        else
        {
            parts.Add("Pode voltar para pneu seco no próximo pit.");
        }

        return string.Join(" ", parts);
    }

    private void EvaluateFuel(RaceEngineerState state, List<RaceAlert> alerts, DateTimeOffset now)
    {
        if (state.Telemetry.OnPitRoad) return;   // na rua de box o combustivel esta sendo tratado; nao alertar

        var plan = state.Fuel;
        if (plan.LapsRemaining is not { } lapsLeft || lapsLeft <= 0)
        {
            _lastAutonomyStep = null;
            _shortfallAnnounced = false;
            return;
        }

        var firedShortfall = false;
        if (plan.Verdict == FuelVerdict.NotEnough && !_shortfallAnnounced && plan.FuelShortfallLiters is { } shortfall && shortfall > 0)
        {
            _shortfallAnnounced = true;
            firedShortfall = true;
            alerts.Add(new RaceAlert("fuel.shortfall", AlertSeverity.Important,
                $"Não dá para terminar sem parar: faltariam {RaceFormat.Liters(shortfall)} nas {lapsLeft} voltas restantes."));
        }
        else if (plan.Verdict != FuelVerdict.NotEnough)
        {
            _shortfallAnnounced = false;
        }

        if (plan.AutonomyLaps is { } autonomy && autonomy < lapsLeft)
        {
            var wholeLaps = (int)Math.Floor(autonomy);
            if (wholeLaps <= 3)
            {
                if (_lastAutonomyStep is null || wholeLaps < _lastAutonomyStep.Value)
                {
                    _lastAutonomyStep = wholeLaps;
                    if (!firedShortfall)
                    {
                        var (severity, text) = wholeLaps switch
                        {
                            3 => (AlertSeverity.Important, "Combustível para mais três voltas."),
                            2 => (AlertSeverity.Important, "Combustível para mais duas voltas."),
                            1 => (AlertSeverity.Critical, "Combustível para mais uma volta."),
                            _ => (AlertSeverity.Critical, "O combustível não completa a próxima volta."),
                        };
                        alerts.Add(new RaceAlert($"fuel.autonomy.{wholeLaps}", severity, text));
                    }
                }
            }
            else
            {
                _lastAutonomyStep = null;   // re-arma quando ha mais de 3 voltas de folga (abasteceu)
            }
        }
        else
        {
            _lastAutonomyStep = null;   // re-arma quando abastece
        }

        if (plan.Samples >= 2 && plan.LastLapPerLap is { } lastLap && plan.MedianPerLap is { } median && median > 0 && lastLap > median * 1.15)
        {
            TryEmit(alerts, "fuel.spike", AlertSeverity.Info,
                $"O consumo subiu nesta volta: {RaceFormat.Liters(lastLap, "0.0")}, contra {RaceFormat.Liters(median, "0.0")} de média.", now,
                TimeSpan.FromSeconds(120));
        }
    }

    private void EvaluatePosition(TelemetrySnapshot t, List<RaceAlert> alerts, DateTimeOffset now)
    {
        if (t.SessionKind != SessionKind.Race || t.Position is not { } position || position <= 0)
        {
            _lastPosition = null;
            _positionSince = null;
            return;
        }

        if (_lastPosition != position)
        {
            _lastPosition = position;
            _positionSince = now;
            _announcedPosition ??= position;
            return;
        }

        if (_positionSince is null || (now - _positionSince.Value).TotalSeconds < PositionConfirmSeconds) return;
        if (_announcedPosition is not { } previous || previous == position) return;
        _announcedPosition = position;
        var delta = Math.Abs(previous - position);
        var text = position < previous
            ? (delta == 1 ? $"Você ganhou uma posição: agora está em {RaceFormat.Ordinal(position)}." : $"Você ganhou {delta} posições: agora está em {RaceFormat.Ordinal(position)}.")
            : (delta == 1 ? $"Você perdeu uma posição: agora está em {RaceFormat.Ordinal(position)}." : $"Você perdeu {delta} posições: agora está em {RaceFormat.Ordinal(position)}.");
        TryEmit(alerts, "race.position", AlertSeverity.Info, text, now, PositionCooldown);
    }

    private void EvaluateLastLap(TelemetrySnapshot t, List<RaceAlert> alerts)
    {
        if (t.SessionKind != SessionKind.Race) return;
        var white = (t.Flags & FlagNames.White) != 0;
        var oneLeft = t.SessionLapsRemainEx == 1 || t.SessionLapsRemain == 1;
        if (!white && !oneLeft) return;

        var lap = t.Lap ?? -1;
        if (_lastLapAnnounced == lap) return;
        _lastLapAnnounced = lap;
        alerts.Add(new RaceAlert("race.lastlap", AlertSeverity.Important, "Última volta. Vai até o fim!"));
    }
}
