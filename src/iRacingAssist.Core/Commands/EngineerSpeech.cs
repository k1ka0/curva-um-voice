using System.Globalization;
using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Coaching;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Race;
using iRacingAssist.Core.Formatting;
using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Commands;

/// <summary>Monta a resposta falada a partir do estado do engenheiro.</summary>
public static class EngineerSpeech
{
    private static readonly CultureInfo PtBr = RaceFormat.PtBr;

    public static string Answer(EngineerIntent intent, RaceEngineerState state) => intent switch
    {
        EngineerIntent.GetFuelLevel => FuelLevel(state),
        EngineerIntent.GetAutonomy => Autonomy(state),
        EngineerIntent.GetConsumption => Consumption(state),
        EngineerIntent.CanFinishRace => CanFinish(state),
        EngineerIntent.GetFuelToEnd => FuelToEnd(state),
        EngineerIntent.FuelSaving => FuelEconomyPlanner.Compute(state.Fuel).Advice,
        EngineerIntent.WhereLosingTime => LosingTime(state),
        EngineerIntent.IdealLap => IdealLap(state),
        EngineerIntent.GetBestLapHistory => BestLapHistory(state),
        EngineerIntent.GetFuelHistory => FuelHistory(state),
        EngineerIntent.GetSessionReport => SessionReport.Build(state.Telemetry.TrackName, state.Telemetry.CarName, state.Telemetry.SessionKind, state.Laps).VoiceSummary,
        EngineerIntent.GetLapTimes => LapTimes(state),
        EngineerIntent.GetSessionInfo => SessionInfo(state),
        EngineerIntent.GetPosition => Position(state),
        EngineerIntent.GetBoxStatus => BoxStatus(state),
        EngineerIntent.GetRacePlan => Plan(state),
        EngineerIntent.GetSide => Side(state),
        EngineerIntent.GetCarAhead => CarAhead(state),
        EngineerIntent.GetCarBehind => CarBehind(state),
        EngineerIntent.GetLeader => Leader(state),
        EngineerIntent.GetIncidents => Incidents(state),
        EngineerIntent.GetRepair => Repair(state),
        EngineerIntent.AskCorner => "Me diga a curva, por exemplo: o que eu faço na curva 4.",
        EngineerIntent.AskGoal => GoalTracker.Build(state.Laps).Text,
        EngineerIntent.VehicleControlUnsupported => "Não tenho comando para faróis ou outros controles do carro: a SDK do iRacing não expõe isso de forma documentada.",
        EngineerIntent.Help => "Você pode perguntar quanto combustível tem, quantas voltas dá, se dá para terminar, quanto economizar, onde está perdendo tempo, sua volta ideal, sua melhor volta guardada ou sua posição. E pode falar comandos de box: coloca trinta litros, abastece até o fim, troca os pneus dianteiros, ativa o reparo rápido, limpa o para-brisa, ou limpa tudo. Também dá para começar ou parar a gravação de telemetria e recarregar as texturas. A lista completa está no botão Comandos válidos, na janela do app.",
        _ => "Não entendi. Experimente perguntar: quanto combustível tenho?",
    };

    private static string Plan(RaceEngineerState s) =>
        s.Plan.Available ? s.Plan.Summary : $"Ainda não consigo montar o plano: {s.Plan.UnavailableReason}.";

    private static string Numbers(double value, string format = "0.0") =>
        value.ToString(format, System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

    private static string WholeSeconds(double seconds)
    {
        var rounded = (int)Math.Round(seconds);
        return rounded == 1 ? "1 segundo" : $"{rounded} segundos";
    }

    private static string MetersText(double meters) =>
        meters >= 1000 ? $"{Numbers(meters / 1000)} quilômetros" : $"{(int)Math.Round(meters / 5.0) * 5} metros";

    private static string Side(RaceEngineerState s)
    {
        if (s.Telemetry.Mode == SourceMode.Disconnected) return "Sem conexão com o iRacing.";
        if (!s.Telemetry.OnTrack) return "Você não está na pista.";
        return s.Telemetry.CarLeftRight switch
        {
            null or 0 => "Não tenho a leitura de carro ao lado agora.",
            1 => "Está limpo: nenhum carro do seu lado.",
            2 => "Tem um carro à sua esquerda.",
            3 => "Tem um carro à sua direita.",
            4 => "Atenção: tem carro dos dois lados!",
            5 => "Tem dois carros à sua esquerda.",
            6 => "Tem dois carros à sua direita.",
            var other => $"Leitura de carro ao lado: código {other}.",
        };
    }

    private static string NeighborSentence(NeighborCar neighbor, string where)
    {
        var c = neighbor.Car;
        var who = c.Number.Length > 0 ? $"{c.Name}, carro {c.Number}" : c.Name;
        var gap = neighbor.GapSeconds is { } g ? $" Cerca de {Numbers(g)} segundos." : "";
        return $"{who} está {MetersText(neighbor.DistanceMeters)} {where}.{gap}";
    }

    private static string CarAhead(RaceEngineerState s)
    {
        if (!s.Field.Available) return "Ainda não tenho os dados dos outros carros na telemetria.";
        return s.Field.CarAhead is { } ahead ? NeighborSentence(ahead, "à frente") : "Não tem ninguém na sua frente na sua classe.";
    }

    private static string CarBehind(RaceEngineerState s)
    {
        if (!s.Field.Available) return "Ainda não tenho os dados dos outros carros na telemetria.";
        return s.Field.CarBehind is { } behind ? NeighborSentence(behind, "atrás") : "Não tem ninguém atrás de você na sua classe.";
    }

    private static string Leader(RaceEngineerState s)
    {
        var f = s.Field;
        if (!f.Available) return "Ainda não tenho os dados dos outros carros na telemetria.";
        if (f.Leader is not { } leader) return "Não sei quem é o líder agora.";
        if (leader.IsPlayer)
        {
            var alsoClass = f.ClassLeader is { IsPlayer: true } || f.ClassLeader is null;
            return alsoClass ? "Você é o líder da corrida e da sua classe!" : "Você é o líder da corrida!";
        }

        var gapLeader = f.GapToLeaderSeconds is { } g ? $", {WholeSeconds(g)} atrás de você." : ".";
        var text = $"O líder é {leader.Name}, carro {leader.Number}{gapLeader}";
        if (f.ClassLeader is { } cl && cl.ClassId == s.Telemetry.PlayerClassId)
        {
            if (cl.IsPlayer)
            {
                text += " Você é o líder da sua classe.";
            }
            else if (cl.CarIdx != leader.CarIdx)
            {
                var gapClass = f.GapToClassLeaderSeconds is { } gc ? $", {WholeSeconds(gc)} à frente" : "";
                text += $" Líder da sua classe: {cl.Name}, carro {cl.Number}{gapClass}.";
            }
        }

        return text;
    }

    private static string Incidents(RaceEngineerState s)
    {
        if (s.Telemetry.IncidentCount is not { } count) return "Não tenho a contagem de incidentes agora.";
        if (s.Telemetry.IncidentLimit is { } limit && limit > 0)
        {
            var left = limit - count;
            if (left <= 0) return $"Você está com {count} de {limit} incidentes — limite atingido.";
            return $"Você tem {count} de {limit} incidentes; faltam {left} para a punição.";
        }

        return count == 1 ? "Você tem 1 incidente nesta sessão." : $"Você tem {count} incidentes nesta sessão.";
    }

    /// <summary>Dica do coach para a curva pedida ("o que eu faco na curva 4?").</summary>
    public static string AnswerCorner(RaceEngineerState s, int corner) => CornerCoach.TipFor(s.Laps, corner).Text;

    private static string Repair(RaceEngineerState s)
    {
        var t = s.Telemetry;
        var parts = new List<string>();
        if (t.PitRepairLeftSec is { } mandatory && mandatory > 0.5) parts.Add($"reparo obrigatório de {Math.Ceiling(mandatory)} segundos");
        if (t.PitOptRepairLeftSec is { } optional && optional > 0.5) parts.Add($"reparo opcional de {Math.Ceiling(optional)} segundos");
        if (t.TowTimeSec is { } tow && tow > 0.5) parts.Add($"guincho em {Math.Ceiling(tow)} segundos");
        return parts.Count == 0 ? "Sem danos para reparar no box." : "No box: " + string.Join(" e ", parts) + ".";
    }

    private static string FuelLevel(RaceEngineerState s)
    {
        var fuel = s.Fuel.FuelLiters;
        if (fuel is null) return "Ainda não tenho leitura de combustível do simulador.";
        var text = $"Você tem {RaceFormat.Liters(fuel.Value)} de combustível.";
        if (s.Fuel.AutonomyLaps is { } laps)
        {
            text += $" Pelo consumo médio, dá para mais {laps.ToString("0", PtBr)} voltas.";
        }
        return text;
    }

    private static string Autonomy(RaceEngineerState s)
    {
        if (s.Fuel.AutonomyLaps is null || s.Fuel.MedianPerLap is null)
        {
            return "Ainda não tenho voltas suficientes para calcular a autonomia.";
        }

        var consumption = s.Fuel.EffectivePerLap ?? s.Fuel.MedianPerLap.Value;
        var basisText = s.Fuel.Basis switch
        {
            FuelBasis.Memory => $"Pelo consumo guardado deste carro nesta pista ({RaceFormat.Liters(consumption, "0.00")} por volta)",
            FuelBasis.InstantRate => $"Pelo consumo instantâneo ({RaceFormat.Liters(consumption, "0.00")} por volta)",
            _ => $"Pelo consumo médio de {RaceFormat.Liters(consumption)}",
        };
        var text = $"{basisText}, o combustível dá para mais {s.Fuel.AutonomyLaps.Value.ToString("0", PtBr)} voltas.";

        if (s.Fuel.LapsRemaining is { } lapsLeft)
        {
            var autonomy = s.Fuel.AutonomyLaps.Value;
            text += autonomy >= lapsLeft
                ? $" Faltam {lapsLeft} voltas para o fim, então dá para terminar."
                : $" Mas faltam {lapsLeft} voltas para o fim, então não dá para terminar.";
        }

        return text;
    }

    private static string Consumption(RaceEngineerState s)
    {
        var plan = s.Fuel;
        if (plan.EffectivePerLap is not > 0)
        {
            return "Ainda não tenho consumo medido nesta sessão.";
        }

        var basis = plan.Basis switch
        {
            FuelBasis.Measured => $"medido em {plan.Samples} volta{(plan.Samples == 1 ? "" : "s")}",
            FuelBasis.InstantRate => "pelo consumo instantâneo, aguardando a primeira volta completa",
            FuelBasis.Memory => $"guardado de {plan.MemorySamples} voltas anteriores",
            _ => "estimado",
        };

        return $"Em média, {RaceFormat.Liters(plan.EffectivePerLap.Value, "0.00")} por volta, {basis}.";
    }

    private static string CanFinish(RaceEngineerState s)
    {
        var plan = s.Fuel;
        if (plan.Verdict == FuelVerdict.Unknown)
        {
            return "Ainda não tenho dados suficientes para dizer se dá para terminar.";
        }

        var lapsLeft = plan.LapsRemaining!.Value;
        var autonomy = plan.AutonomyLaps ?? 0;

        return plan.Verdict switch
        {
            FuelVerdict.Enough =>
                $"Sim. Faltam {lapsLeft} voltas e o combustível dá para {autonomy.ToString("0", PtBr)}, com margem de segurança.",
            FuelVerdict.Marginal =>
                $"Está no limite. Faltam {lapsLeft} voltas e o combustível dá para {autonomy.ToString("0", PtBr)}, sem margem de segurança. Recomendo planejar um pit stop.",
            _ =>
                $"Não. Faltam {lapsLeft} voltas e o combustível dá para {autonomy.ToString("0", PtBr)}. Vão faltar {RaceFormat.Liters(plan.FuelShortfallLiters ?? 0)}.",
        };
    }

    private static string FuelToEnd(RaceEngineerState s)
    {
        var plan = s.Fuel;
        if (plan.FuelNeededLiters is null || plan.LapsRemaining is null)
        {
            return "Ainda não tenho dados suficientes para calcular o combustível até o fim.";
        }

        var text = $"Para terminar faltam {RaceFormat.Liters(plan.FuelNeededLiters.Value)}, já com a margem de segurança de {RaceFormat.Number(plan.MarginLaps ?? 0, "0.0")} volta.";
        if (plan.FuelShortfallLiters is { } shortfall && shortfall > 0)
        {
            text += $" Você tem {RaceFormat.Liters(plan.FuelLiters ?? 0)} e faltariam {RaceFormat.Liters(shortfall)}.";
        }
        else if (plan.FuelLiters is { } fuel)
        {
            text += $" Você tem {RaceFormat.Liters(fuel)} no tanque.";
        }

        return text;
    }

    private static string LapTimes(RaceEngineerState s)
    {
        var t = s.Telemetry;
        if (t.LapLastSec is null && t.LapBestSec is null)
        {
            return "Ainda não tenho tempos de volta.";
        }

        return $"Sua última volta foi {RaceFormat.LapTime(t.LapLastSec)}. Sua melhor volta foi {RaceFormat.LapTime(t.LapBestSec)}.";
    }

    private static string SessionInfo(RaceEngineerState s)
    {
        var t = s.Telemetry;
        if (t.SessionKind == SessionKind.Unknown && string.IsNullOrEmpty(t.TrackName))
        {
            return "Ainda não tenho os dados da sessão.";
        }

        var kind = RaceFormat.SessionKindText(t.SessionKind).ToLower(PtBr);
        var text = string.IsNullOrEmpty(t.TrackName)
            ? $"Você está em {kind}."
            : $"Você está em {kind} em {t.TrackName}.";
        if (!string.IsNullOrEmpty(t.CarName)) text += $" Carro: {t.CarName}.";
        if (t.Lap is { } lap)
        {
            text += t.SessionLapsTotal is { } total ? $" Volta {lap} de {total}." : $" Volta {lap}.";
        }

        return text;
    }

    private static string BoxStatus(RaceEngineerState s)
    {
        var t = s.Telemetry;
        if (t.Mode == SourceMode.Disconnected) return "Sem conexão com o iRacing: não sei o que está marcado no box.";

        var summary = PitServiceFlags.Describe(t.PitSvcFlags, t.PitSvcFuelLiters);
        return summary == "Nada marcado"
            ? "Nada marcado no box para o próximo pit stop."
            : $"Está marcado no box: {summary}.";
    }

    private static string LosingTime(RaceEngineerState s)
    {
        var laps = s.Laps.Where(l => l.Valid && l.LapTimeSec > 0).OrderBy(l => l.LapNumber).ToList();
        if (laps.Count < 2)
        {
            return "Ainda preciso de pelo menos duas voltas válidas para comparar onde você está perdendo tempo.";
        }

        var best = laps.OrderBy(l => l.LapTimeSec).First();
        var compared = laps[^1];
        var usingLast = compared.LapNumber != best.LapNumber;
        if (!usingLast) compared = laps[^2];

        var cmp = DrivingPerformanceAnalyzer.Compare(best, compared);
        var intro = usingLast
            ? $"Comparando sua última volta, {RaceFormat.LapTime(compared.LapTimeSec)}, com sua melhor, {RaceFormat.LapTime(best.LapTimeSec)}"
            : $"Sua última volta foi a sua melhor, {RaceFormat.LapTime(best.LapTimeSec)}. Comparando com a volta anterior, {RaceFormat.LapTime(compared.LapTimeSec)}";

        if (cmp.WorstSector is null && cmp.WorstPointPct is null)
        {
            return $"{intro}: não encontrei uma perda concreta em setor nenhum.";
        }

        var text = cmp.WorstSector is { } sector
            ? $"{intro}, a maior perda foi no {SessionReport.OrdinalSector(sector)} setor: {cmp.WorstSectorDeltaSec.ToString("0.00", PtBr)} segundo."
            : $"{intro}, o tempo ficou {cmp.DeltaSec.ToString("0.00", PtBr)} segundo acima.";

        if (cmp.WorstPointPct is { } pct)
        {
            text += $" No ponto {pct}% da volta você passou {RaceFormat.Number(cmp.WorstPointSpeedLossKmh, "0")} km/h mais lento do que na melhor.";
        }

        if (cmp.BrakeEarlierMeters is > 15)
        {
            text += $" Você começou a frear {RaceFormat.Number(cmp.BrakeEarlierMeters.Value, "0")} metros antes.";
        }

        if (cmp.ThrottleLaterSec is > 0.05)
        {
            text += $" E voltou a acelerar por completo {cmp.ThrottleLaterSec.Value.ToString("0.00", PtBr)} segundo depois.";
        }

        return text;
    }

    private static string IdealLap(RaceEngineerState s)
    {
        var ideal = DrivingPerformanceAnalyzer.IdealLap(s.Laps);
        if (!ideal.HasData)
        {
            return "Ainda não tenho voltas válidas suficientes para montar a volta ideal.";
        }

        var sectors = string.Join(", ", ideal.BestSectorsSec.Select((time, i) => $"{SessionReport.OrdinalSector(i + 1)} setor em {RaceFormat.LapTime(time)}"));
        return $"Sua volta ideal, somando os melhores setores, é {RaceFormat.LapTime(ideal.IdealTimeSec)}: {sectors}.";
    }

    private static string BestLapHistory(RaceEngineerState s)
    {
        var history = s.History;
        if (history.BestLapSec is not { } best)
        {
            return "Ainda não tenho voltas guardadas neste circuito com este carro.";
        }

        var when = history.BestLapAt is { } at ? $" em {at.ToLocalTime():dd/MM}" : "";
        var text = $"Sua melhor volta guardada neste circuito com este carro é {RaceFormat.LapTime(best)}{when}, entre {history.Laps} volta{(history.Laps == 1 ? "" : "s")}.";
        var sessionBest = s.Laps.Where(l => l.Valid && l.LapTimeSec > 0).OrderBy(l => l.LapTimeSec).FirstOrDefault();
        if (sessionBest is not null)
        {
            text += $" Nesta sessão a melhor é {RaceFormat.LapTime(sessionBest.LapTimeSec)}.";
        }

        return text;
    }

    private static string FuelHistory(RaceEngineerState s)
    {
        var history = s.History;
        if (history.AverageFuelPerLap is not { } average)
        {
            return "Ainda não tenho consumo guardado para este carro nesta pista.";
        }

        var text = $"Seu consumo médio guardado com este carro é de {RaceFormat.Liters(average, "0.00")} por volta, em {history.Laps} volta{(history.Laps == 1 ? "" : "s")}.";
        if (history.WorstSectorUsually is { } worst)
        {
            text += $" E você costuma perder mais tempo no {SessionReport.OrdinalSector(worst)} setor.";
        }

        return text;
    }

    private static string Position(RaceEngineerState s)
    {
        var t = s.Telemetry;
        if (t.Position is null) return "Ainda não tenho sua posição.";
        var text = $"Você está em {RaceFormat.Ordinal(t.Position.Value)}";
        if (t.ClassPosition is { } cls && t.ClassPosition != t.Position)
        {
            text += $", {RaceFormat.Ordinal(cls)} na sua classe";
        }

        if (t.TotalCars is { } total) text += $", entre {total} carros";
        return text + ".";
    }
}
