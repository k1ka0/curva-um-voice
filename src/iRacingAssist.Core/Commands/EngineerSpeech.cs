using System.Globalization;
using iRacingAssist.Core.Engineer;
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
        EngineerIntent.CanFinishRace => CanFinish(state),
        EngineerIntent.GetFuelToEnd => FuelToEnd(state),
        EngineerIntent.FuelSaving => FuelEconomyPlanner.Compute(state.Fuel).Advice,
        EngineerIntent.GetLapTimes => LapTimes(state),
        EngineerIntent.GetSessionInfo => SessionInfo(state),
        EngineerIntent.GetPosition => Position(state),
        EngineerIntent.GetBoxStatus => BoxStatus(state),
        EngineerIntent.VehicleControlUnsupported => "Não tenho comando para faróis ou outros controles do carro: a SDK do iRacing não expõe isso de forma documentada.",
        EngineerIntent.Help => "Você pode perguntar quanto combustível tem, quantas voltas dá, se dá para terminar, quanto economizar, sua melhor volta ou sua posição. E pode falar comandos de box: coloca trinta litros, abastece até o fim, troca os pneus dianteiros, ativa o reparo rápido, limpa o para-brisa, ou limpa tudo.",
        _ => "Não entendi. Experimente perguntar: quanto combustível tenho?",
    };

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
