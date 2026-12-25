using System.Globalization;
using iRacingAssist.Core.Formatting;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Strategy;

/// <summary>Um trecho do plano (stint) até a próxima parada ou o fim da corrida.</summary>
public sealed record StintPlan(int Index, int StartLap, int EndLap, int Laps, int FuelToAddLiters, bool IsFinal);

/// <summary>
/// Alternativa à última parada curta: economizar um pouco por volta e não parar (ou pular a última parada).
/// </summary>
public sealed record SaveAlternative(int LapsToSave, double TotalLiters, double PerLapLiters, double PercentOfLap, bool SkipsLastStopOnly);

/// <summary>
/// Plano de corrida por combustível/tempo: quantas paradas, quando parar (janela em voltas),
/// quanto colocar em cada parada e quanto tempo cada trecho dura.
/// </summary>
public sealed record RacePlan
{
    public bool Available { get; init; }
    public string UnavailableReason { get; init; } = "";
    public int LapsRemaining { get; init; }
    public int StopsPlanned { get; init; }
    public IReadOnlyList<StintPlan> Stints { get; init; } = Array.Empty<StintPlan>();
    public int? NextStopInLaps { get; init; }
    public int? NextStopWindowFromLaps { get; init; }
    public int? NextStopWindowToLaps { get; init; }
    public int? NextStopWindowFromLap { get; init; }
    public int? NextStopWindowToLap { get; init; }
    public int? NextFuelLiters { get; init; }

    /// <summary>Quando a última parada é curta, a alternativa de economizar combustível (por voltas na conta).</summary>
    public SaveAlternative? SaveAlternative { get; init; }

    public double LapSeconds { get; init; }
    public double PitLossSeconds { get; init; }

    /// <summary>Texto falado (resposta a "como está o plano?" e à oferta no início da corrida).</summary>
    public string Summary { get; init; } = "";

    /// <summary>Linha curta para o cartão de estratégia.</summary>
    public string ShortLine { get; init; } = "";
}

/// <summary>
/// Calcula o plano de stints: enche o tanque nas paradas intermediárias e coloca só o necessário
/// na última; a parada acontece quando o combustível deixaria de cobrir uma volta com a margem.
/// O consumo e a volta estimada vem do mesmo FuelPlan usado nas respostas ("dá para terminar?").
/// </summary>
public static class RacePlanCalculator
{
    private static readonly CultureInfo PtBr = RaceFormat.PtBr;

    public static RacePlan Compute(FuelPlan fuel, TelemetrySnapshot s, double pitLossSeconds = 30)
    {
        if (s.Mode == SourceMode.Disconnected) return Unavailable("sem conexão com o iRacing");
        if (s.FuelTankMaxLiters is not > 1) return Unavailable("não sei a capacidade do tanque deste carro");
        if (fuel.EffectivePerLap is not > 0.01) return Unavailable("ainda não tenho consumo por volta");
        if (fuel.LapsRemaining is not > 0) return Unavailable("não sei quantas voltas faltam (a sessão precisa ter tempo ou voltas definidos)");
        if (fuel.FuelLiters is not { } current) return Unavailable("sem leitura de combustível");

        var tank = s.FuelTankMaxLiters!.Value;
        var perLap = fuel.EffectivePerLap!.Value;
        var laps = fuel.LapsRemaining!.Value;
        var marginLaps = Math.Max(0, fuel.MarginLaps ?? 0);
        var reserve = marginLaps * perLap;
        if (tank <= perLap * 1.5 + reserve) return Unavailable("o tanque deste carro não comporta uma volta com a margem");
        var lapSec = fuel.EstimatedLapSec is > 5 ? fuel.EstimatedLapSec!.Value : 90.0;
        var currentLap = Math.Max(1, s.Lap ?? 1);

        // simulação volta a volta a partir de agora (guarda tambem o deficit: litros que faltariam sem a parada)
        var stops = new List<(int AtLapsFromNow, int Liters, double Deficit)>();
        var level = current;
        var done = 0;
        var guard = 0;
        while (done < laps && guard++ < 10000)
        {
            if (level < perLap + reserve)
            {
                var lapsAfter = laps - done;
                var neededToFinish = lapsAfter * perLap + reserve - level;
                var room = tank - level;
                var add = Math.Min(room, neededToFinish);
                var liters = (int)Math.Ceiling(add - 0.001);
                if (liters < 1) liters = 1;
                if (liters > (int)Math.Floor(room)) liters = (int)Math.Floor(room);
                if (liters < 1) break;
                stops.Add((done, liters, neededToFinish));
                level += liters;
            }

            level -= perLap;
            done++;
        }

        // stints: do agora até a 1ª parada, entre paradas, e o último trecho até o fim
        var stints = new List<StintPlan>();
        var previous = 0;
        for (var i = 0; i < stops.Count; i++)
        {
            var stop = stops[i];
            var isLastStop = i == stops.Count - 1;
            stints.Add(new StintPlan(
                i + 1,
                currentLap + previous,
                currentLap + Math.Max(previous, stop.AtLapsFromNow) - 1,
                stop.AtLapsFromNow - previous,
                stop.Liters,
                isLastStop));
            previous = stop.AtLapsFromNow;
        }

        var finalLaps = laps - previous;
        stints.Add(new StintPlan(stints.Count + 1, currentLap + previous, currentLap + laps - 1, finalLaps, 0, true));

        int? nextInLaps = null;
        int? winFrom = null, winTo = null, winFromLap = null, winToLap = null, nextFuel = null;
        if (stops.Count > 0)
        {
            var first = stops[0];
            nextInLaps = first.AtLapsFromNow;
            nextFuel = first.Liters;
            // janela: uma volta antes/depois da parada planejada
            winFrom = Math.Max(0, first.AtLapsFromNow - 1);
            winTo = Math.Min(laps, first.AtLapsFromNow + 1);
            var stopLap = currentLap + Math.Max(0, first.AtLapsFromNow - 1);   // volta em que entra no box ao fim
            winFromLap = Math.Max(currentLap, stopLap - 1);
            winToLap = stopLap + 1;
        }

        SaveAlternative? save = null;
        if (stops.Count > 0)
        {
            var last = stops[^1];
            var lapsToSave = laps - last.AtLapsFromNow;
            if (lapsToSave >= 1 && last.Deficit > 0.05)
            {
                var perLapSave = last.Deficit / lapsToSave;
                if (last.Deficit <= perLap * 1.5 && perLapSave <= perLap * 0.15)
                {
                    save = new SaveAlternative(lapsToSave, last.Deficit, perLapSave, perLapSave / perLap * 100.0, stops.Count > 1);
                }
            }
        }

        var summary = BuildSummary(laps, stops.Select(s => (s.AtLapsFromNow, s.Liters)).ToList(), currentLap, lapSec, perLap, tank, marginLaps, pitLossSeconds, save);
        var shortLine = stops.Count == 0
            ? $"Plano: sem paradas por combustível nas {laps} voltas restantes"
            : $"Plano: {stops.Count} parada{(stops.Count == 1 ? "" : "s")} · próxima volta {winFromLap}–{winToLap} · +{nextFuel} L · tanque dá ~{(int)Math.Floor((tank - reserve) / perLap)} voltas"
              + (save is not null ? $" · ou economize {save.PerLapLiters.ToString("0.#", PtBr)} L/volta" : "");

        return new RacePlan
        {
            Available = true,
            LapsRemaining = laps,
            StopsPlanned = stops.Count,
            Stints = stints,
            NextStopInLaps = nextInLaps,
            NextStopWindowFromLaps = winFrom,
            NextStopWindowToLaps = winTo,
            NextStopWindowFromLap = winFromLap,
            NextStopWindowToLap = winToLap,
            NextFuelLiters = nextFuel,
            SaveAlternative = save,
            LapSeconds = lapSec,
            PitLossSeconds = pitLossSeconds,
            Summary = summary,
            ShortLine = shortLine,
        };
    }

    private static RacePlan Unavailable(string reason) => new() { Available = false, UnavailableReason = reason };

    private static string BuildSummary(int laps, List<(int AtLapsFromNow, int Liters)> stops, int currentLap,
        double lapSec, double perLap, double tank, double marginLaps, double pitLossSeconds, SaveAlternative? save)
    {
        var minutes = laps * lapSec / 60.0;
        var header = $"Plano para as {laps} voltas restantes ({(int)Math.Round(minutes)} min): ";
        var marginText = marginLaps.ToString("0.#", PtBr);
        var marginWord = marginLaps > 1.01 ? "voltas" : "volta";
        if (stops.Count == 0)
        {
            return header + $"sem paradas por combustível — o tanque dá as {laps} voltas com {marginText} {marginWord} de margem.";
        }

        var parts = new List<string>
        {
            stops.Count == 1 ? "1 parada por combustível." : $"{stops.Count} paradas por combustível.",
        };
        for (var i = 0; i < stops.Count; i++)
        {
            var stop = stops[i];
            var stopLap = currentLap + Math.Max(0, stop.AtLapsFromNow - 1);
            var from = Math.Max(currentLap, stopLap - 1);
            var to = stopLap + 1;
            var lapText = $"entre as voltas {from} e {to}";
            var n = i + 1;
            string ordinal;
            if (n == 1) ordinal = "primeira";
            else if (n == 2) ordinal = "segunda";
            else if (n == 3) ordinal = "terceira";
            else ordinal = n + "ª";
            var isLast = i == stops.Count - 1;
            var tail = isLast ? " (só o necessário para terminar)." : ".";
            parts.Add($"A {ordinal} {lapText}: coloque {stop.Liters} litros{tail}");
        }

        var stintLaps = (int)Math.Floor((tank - marginLaps * perLap) / perLap);
        parts.Add($"Tanque cheio dá cerca de {stintLaps} voltas; margem de {marginText} {marginWord}.");
        if (pitLossSeconds > 0) parts.Add($"Cada parada custa uns {Math.Round(pitLossSeconds / 5) * 5} segundos.");
        if (save is not null)
        {
            var liters = save.PerLapLiters.ToString("0.##", PtBr);
            var pct = save.PercentOfLap.ToString("0", PtBr);
            var where = save.LapsToSave == 1 ? "na última volta"
                : save.SkipsLastStopOnly ? $"nas {save.LapsToSave} voltas finais" : $"nas {save.LapsToSave} voltas restantes";
            parts.Add(save.SkipsLastStopOnly
                ? $"Alternativa: pular a última parada e economizar {liters} litros por volta ({pct}%) {where}."
                : $"Alternativa: não parar e economizar {liters} litros por volta ({pct}%) {where}.");
        }

        return header + string.Join(" ", parts);
    }
}
