using System.Globalization;
using System.Text.RegularExpressions;
using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Coaching;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Formatting;
using iRacingAssist.Core.Race;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Commands;

/// <summary>
/// Resumo deterministico do estado para a IA responder perguntas livres: TODOS os numeros que o
/// engenheiro pode dizer (pt-BR). A resposta da IA so e aceita se cada numero dela existir aqui
/// (Validate): o modelo nunca inventa nem calcula.
/// </summary>
public static class FactSheet
{
    private static readonly CultureInfo PtBr = RaceFormat.PtBr;
    private static readonly Regex Clock = new(@"(\d{1,2}):(\d{2})(?:\.(\d{1,3}))?", RegexOptions.Compiled);
    private static readonly Regex Number = new(@"\d+(?:[.,]\d+)?", RegexOptions.Compiled);

    public static string Build(RaceEngineerState state)
    {
        var lines = new List<string>();
        var t = state.Telemetry;
        if (t.Mode == SourceMode.Disconnected)
        {
            lines.Add("Sessão: sem conexão com o iRacing (sem dados)");
            return string.Join("\n", lines);
        }

        var session = RaceFormat.SessionKindText(t.SessionKind);
        var lapInfo = t.Lap is { } lap
            ? (t.SessionLapsTotal is { } total ? $"volta {lap} de {total}" : $"volta {lap}")
            : "volta desconhecida";
        lines.Add($"Sessão: {session}; pista {t.TrackName}; carro {t.CarName}; {lapInfo}");
        if (t.Position is { } pos)
        {
            lines.Add(t.TotalCars is { } cars ? $"Posição: {pos} de {cars}" : $"Posição: {pos}");
        }

        var fuel = state.Fuel;
        var fuelParts = new List<string>();
        if (fuel.FuelLiters is { } liters) fuelParts.Add($"{liters.ToString("0.0", PtBr)} litros");
        if (fuel.EffectivePerLap is { } perLap) fuelParts.Add($"consumo {perLap.ToString("0.00", PtBr)} litros por volta");
        if (fuel.AutonomyLaps is { } autonomy) fuelParts.Add($"autonomia {Math.Floor(autonomy):0} voltas");
        if (fuel.LapsRemaining is { } remaining) fuelParts.Add($"faltam {remaining} voltas");
        if (fuel.FuelNeededLiters is { } needed) fuelParts.Add($"precisa {needed.ToString("0.0", PtBr)} litros para terminar");
        if (fuel.FuelShortfallLiters is { } shortfall && shortfall > 0) fuelParts.Add($"falta {shortfall.ToString("0.0", PtBr)} litros");
        if (fuelParts.Count > 0) lines.Add("Combustível: " + string.Join("; ", fuelParts));

        if (state.Plan.Available)
        {
            var p = state.Plan;
            var planText = p.StopsPlanned == 0
                ? "sem paradas por combustível"
                : $"{p.StopsPlanned} parada{(p.StopsPlanned == 1 ? "" : "s")}";
            if (p.NextStopWindowFromLap is { } from && p.NextStopWindowToLap is { } to) planText += $"; próxima parada entre as voltas {from} e {to}";
            if (p.NextFuelLiters is { } nextFuel) planText += $"; colocar {nextFuel} litros";
            lines.Add("Plano: " + planText);
        }

        if (state.Field.Available)
        {
            var rel = new List<string>();
            if (state.Field.CarAhead is { } ahead) rel.Add($"frente: {ahead.Car.Name} carro {ahead.Car.Number}, {Neighbor(ahead)}");
            if (state.Field.CarBehind is { } behind) rel.Add($"atrás: {behind.Car.Name} carro {behind.Car.Number}, {Neighbor(behind)}");
            if (state.Field.Leader is { } leader && !leader.IsPlayer && state.Field.GapToLeaderSeconds is { } gapLeader)
            {
                rel.Add($"líder {leader.Name} carro {leader.Number} a {(int)Math.Round(gapLeader)} segundos");
            }

            if (rel.Count > 0) lines.Add("Relativos: " + string.Join("; ", rel));
        }

        if (t.IncidentCount is { } incidents)
        {
            lines.Add(t.IncidentLimit is { } limit ? $"Incidentes: {incidents} de {limit}" : $"Incidentes: {incidents}");
        }

        var weather = new List<string>();
        if (t.TrackWetness is { } wet) weather.Add(wet >= 3 ? $"pista molhada (umidade {wet})" : $"pista seca (umidade {wet})");
        if (t.Precipitation is { } rain) weather.Add($"chuva {rain.ToString("0.0", PtBr)}");
        if (t.AirTempC is { } air) weather.Add($"ar {air.ToString("0", PtBr)} graus");
        if (t.TrackTempC is { } trackTemp) weather.Add($"pista {trackTemp.ToString("0", PtBr)} graus");
        if (weather.Count > 0) lines.Add("Clima: " + string.Join("; ", weather));

        if (t.PitSvcFlags is { } pitFlags && pitFlags > 0)
        {
            lines.Add("Box marcado: " + PitServiceFlags.Describe(pitFlags, t.PitSvcFuelLiters));
        }

        var valid = state.Laps.Where(l => l.Valid && l.LapTimeSec > 0).ToList();
        var best = valid.OrderBy(l => l.LapTimeSec).FirstOrDefault();
        if (best is not null) lines.Add($"Melhor volta: {RaceFormat.LapTime(best.LapTimeSec)} (volta {best.LapNumber})");
        if (t.LapLastSec is { } last) lines.Add($"Última volta: {RaceFormat.LapTime(last)}");
        var ideal = DrivingPerformanceAnalyzer.IdealLap(valid);
        if (ideal.HasData) lines.Add($"Volta ideal: {RaceFormat.LapTime(ideal.IdealTimeSec)}");

        var reference = CornerCoach.ReferenceLap(state.Laps);
        var target = CornerCoach.LastLapWithCorners(state.Laps, reference);
        if (reference is not null && target is not null)
        {
            var deltas = CornerAnalyzer.Compare(reference, target)
                .Where(d => d.Matched)
                .OrderByDescending(d => d.DeltaTimeSec)
                .Take(3)
                .ToList();
            if (deltas.Count > 0)
            {
                lines.Add("Curvas (última volta vs melhor): " + string.Join("; ", deltas.Select(d =>
                    $"curva {d.CornerIndex}: {(d.DeltaTimeSec >= 0 ? "+" : "")}{d.DeltaTimeSec.ToString("0.00", PtBr)} segundos, {d.Note}")));
            }
        }

        return string.Join("\n", lines);
    }

    private static string Neighbor(NeighborCar n)
    {
        var gap = n.GapSeconds is { } g ? $"{g.ToString("0.0", PtBr)} segundos" : "gap desconhecido";
        return $"{gap}, {(int)Math.Round(n.DistanceMeters / 5.0) * 5} metros";
    }

    /// <summary>Valores numericos de um texto: tempos (1:33.054 → 93.054), decimais com virgula ou ponto, inteiros.</summary>
    public static IReadOnlyList<double> Numbers(string? text)
    {
        var list = new List<double>();
        if (string.IsNullOrWhiteSpace(text)) return list;

        foreach (Match m in Clock.Matches(text))
        {
            var minutes = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var seconds = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            var fraction = m.Groups[3].Success ? double.Parse("0." + m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
            list.Add(minutes * 60 + seconds + fraction);
        }

        var rest = Clock.Replace(text, " ");
        foreach (Match m in Number.Matches(rest))
        {
            if (double.TryParse(m.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) list.Add(v);
        }

        return list;
    }

    /// <summary>Verdadeiro se TODOS os numeros da resposta aparecem no resumo (tolerancia 0,011 para formatos como 18,2 × 18,20).</summary>
    public static bool Validate(string? answer, string? facts)
    {
        var answerNumbers = Numbers(answer);
        if (answerNumbers.Count == 0) return true;
        var factNumbers = Numbers(facts);
        foreach (var n in answerNumbers)
        {
            if (!factNumbers.Any(f => Math.Abs(f - n) <= 0.011)) return false;
        }

        return true;
    }
}
