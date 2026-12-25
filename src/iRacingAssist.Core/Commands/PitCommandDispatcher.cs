using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Commands;

public enum CommandState
{
    None,
    Sent,
    Confirmed,
    NotConfirmed,
    Rejected,
}

public sealed record CommandFeedback(CommandState State, string Message, string Detail, DateTimeOffset At);

/// <summary>
/// Executa comandos de box/chat com as travas do documento mestre:
/// valida -> checa se o piloto esta no carro -> consulta capacidades -> envia -> confirma pela telemetria.
/// Nunca responde "executado" so porque a mensagem foi enviada ao simulador.
/// </summary>
public sealed class PitCommandDispatcher
{
    private readonly TimeSpan _confirmWindow;

    private readonly ICarCommandSender _sender;
    private readonly Func<RaceEngineerState> _state;
    private readonly Func<ChatMacroLibrary> _macros;
    private Pending? _pending;

    public PitCommandDispatcher(ICarCommandSender sender, Func<RaceEngineerState> state, Func<ChatMacroLibrary> macros, TimeSpan? confirmWindow = null)
    {
        _sender = sender;
        _state = state;
        _macros = macros;
        _confirmWindow = confirmWindow ?? TimeSpan.FromSeconds(2.0);
        Last = new CommandFeedback(CommandState.None, "", "", DateTimeOffset.Now);
    }

    public CommandFeedback Last { get; private set; }

    /// <summary>Tipo do ultimo pedido executado (usado para saber se o piloto comandou o box manualmente).</summary>
    public CarRequestKind LastRequestKind { get; private set; }

    public event Action<CommandFeedback>? Changed;

    public CommandFeedback Execute(CarRequest request)
    {
        LastRequestKind = request.Kind;
        var state = _state();
        var snapshot = state.Telemetry;

        if (snapshot.Mode == SourceMode.Disconnected)
        {
            return Publish(CommandState.Rejected, "Sem conexão com o iRacing. Comando não enviado.", "");
        }

        if (request.IsChat) return ExecuteChat(request);

        if (request.Kind is CarRequestKind.TelemetryStart or CarRequestKind.TelemetryStop or CarRequestKind.ReloadTextures)
        {
            return ExecuteSdk(request);
        }

        if (!DriverInCar(snapshot))
        {
            return Publish(CommandState.Rejected,
                "Não estou te vendo no carro: o iRacing só aceita comandos de box com o piloto dentro do carro.",
                "");
        }

        var plan = Resolve(request, state, out var reject);
        if (reject is not null)
        {
            return Publish(CommandState.Rejected, reject, "");
        }

        foreach (var step in plan.Steps)
        {
            if (!_sender.SendPitCommand(step.Kind, step.Value))
            {
                return Publish(CommandState.Rejected, "O simulador não aceitou o comando.", "");
            }
        }

        if (!plan.Expectation.Verifiable)
        {
            // comando sem confirmacao possivel pela telemetria: nao promete confirmacao
            _pending = null;
            return Publish(CommandState.Sent, $"Copiado. {Capitalize(plan.Description)}. Este comando não tem confirmação pela telemetria.", "Estado não verificável.");
        }

        _pending = new Pending(plan.Expectation, DateTimeOffset.Now + _confirmWindow, plan.Description);
        return Publish(CommandState.Sent, $"Copiado. {Capitalize(plan.Description)}. Ainda aguardando a confirmação do simulador.", "Enviado; aguardando confirmação.");
    }

    private CommandFeedback ExecuteChat(CarRequest request)
    {
        var macros = _macros();
        var slot = macros.FindMacro(request.Chat);
        if (slot is null)
        {
            return Publish(CommandState.Rejected,
                $"Não tenho atalho de chat para “{request.Description}” configurado no app.ini do iRacing.", "");
        }

        if (!_sender.SendChatMacro(slot.Value - 1))
        {
            return Publish(CommandState.Rejected, "O simulador não aceitou a mensagem de chat.", "");
        }

        var text = macros.TextOf(slot.Value) ?? "";
        return Publish(CommandState.Sent, $"Copiado. Enviado no chat: {text}.", "Chat enviado; sem confirmação pela telemetria.");
    }

    /// <summary>Comandos do SDK que nao sao de box nem de chat: gravacao de telemetria (.ibt) e recarregar texturas.</summary>
    private CommandFeedback ExecuteSdk(CarRequest request)
    {
        bool ok;
        string message;
        string detail;
        switch (request.Kind)
        {
            case CarRequestKind.TelemetryStart:
                ok = _sender.SendTelemCommand(1);
                message = _sender.IsDemo
                    ? "Copiado. Gravação de telemetria iniciada (modo demonstração: não há arquivo .ibt real)."
                    : "Copiado. Gravação de telemetria iniciada — o iRacing grava o arquivo .ibt desta sessão.";
                detail = "TelemCommand (start).";
                break;
            case CarRequestKind.TelemetryStop:
                ok = _sender.SendTelemCommand(0);
                message = "Copiado. Gravação de telemetria encerrada.";
                detail = "TelemCommand (stop).";
                break;
            default:
                ok = _sender.SendReloadTextures(0);
                message = "Copiado. Texturas recarregadas.";
                detail = "ReloadTextures (all).";
                break;
        }

        return ok
            ? Publish(CommandState.Sent, message, detail + " Sem confirmação pela telemetria.")
            : Publish(CommandState.Rejected, "O simulador não aceitou o comando.", "");
    }

    /// <summary>Chamado a cada leitura de telemetria para confirmar o comando pendente.</summary>
    public void OnSnapshot(TelemetrySnapshot snapshot)
    {
        if (_pending is null) return;
        // comandos de box so configuram algo com o piloto no carro: se saiu, nao da mais para confirmar
        if (snapshot.Mode == SourceMode.Disconnected)
        {
            _pending = null;
            Publish(CommandState.NotConfirmed, "Perdemos a conexão com o iRacing antes da confirmação.", "");
            return;
        }

        if (_pending.Expectation.Verifiable && _pending.Expectation.IsSatisfiedBy(snapshot))
        {
            var description = _pending.Description;
            _pending = null;
            Publish(CommandState.Confirmed, $"Confirmado pelo simulador: {description}.", "Confirmado pela leitura de PitSvFlags/PitSvFuel.");
            return;
        }

        if (DateTimeOffset.Now > _pending.Deadline)
        {
            var description = _pending.Description;
            _pending = null;
            Publish(CommandState.NotConfirmed,
                $"Atenção: o simulador não confirmou “{description}”; confira o painel de pit do iRacing.",
                "Janela de confirmação expirada.");
        }
    }

    public void ClearPending()
    {
        _pending = null;
    }

    private CommandFeedback Publish(CommandState state, string message, string detail)
    {
        Last = new CommandFeedback(state, message, detail, DateTimeOffset.Now);
        Changed?.Invoke(Last);
        return Last;
    }

    public static bool DriverInCar(TelemetrySnapshot s) => s.OnTrack || s.OnPitRoad;

    // ------------------------------------------------------------------

    private sealed record Step(CarCommandKind Kind, int Value);
    private sealed record Expectation(bool Verifiable, int Mask, int Bits, double? Fuel, double FuelTolerance)
    {
        public bool IsSatisfiedBy(TelemetrySnapshot s)
        {
            if (!Verifiable) return true;
            var flags = s.PitSvcFlags ?? 0;
            if ((flags & Mask) != Bits) return false;
            if (Fuel is { } expected && s.PitSvcFuelLiters is { } actual && Math.Abs(actual - expected) > FuelTolerance) return false;
            return true;
        }
    }

    private sealed record Plan(List<Step> Steps, Expectation Expectation, string Description);

    private Plan Resolve(CarRequest request, RaceEngineerState state, out string? reject)
    {
        reject = null;
        var snapshot = state.Telemetry;
        switch (request.Kind)
        {
            case CarRequestKind.FuelExact:
                if (request.Liters < 1 || request.Liters > 300)
                {
                    reject = "A quantidade de combustível precisa ficar entre 1 e 300 litros.";
                    return EmptyPlan();
                }

                return new Plan(
                    new List<Step> { new(CarCommandKind.Fuel, request.Liters) },
                    new Expectation(true, PitServiceFlags.Fuel, PitServiceFlags.Fuel, request.Liters, Math.Max(1.0, request.Liters * 0.05)),
                    request.Description);

            case CarRequestKind.FuelToFinish:
            {
                var plan = state.Fuel;
                if (plan.EffectivePerLap is not > 0 || plan.LapsRemaining is null)
                {
                    reject = "Ainda não tenho consumo e voltas restantes confiáveis para calcular o combustível até o fim.";
                    return EmptyPlan();
                }

                var laps = plan.LapsRemaining.Value + Math.Max(0, plan.MarginLaps ?? 0);
                var needed = laps * plan.EffectivePerLap.Value - (plan.FuelLiters ?? 0);
                if (needed <= 0.3)
                {
                    return new Plan(
                        new List<Step> { new(CarCommandKind.ClearFuel, 0) },
                        new Expectation(true, PitServiceFlags.Fuel, 0, null, 0),
                        "combustível atual já dá até o fim — abastecimento desmarcado");
                }

                var liters = (int)Math.Ceiling(needed);
                return new Plan(
                    new List<Step> { new(CarCommandKind.Fuel, liters) },
                    new Expectation(true, PitServiceFlags.Fuel, PitServiceFlags.Fuel, liters, Math.Max(1.0, liters * 0.05)),
                    $"auto fuel: {liters} litros até o fim");
            }

            case CarRequestKind.FillTank:
            {
                var tank = snapshot.FuelTankMaxLiters is > 0 ? snapshot.FuelTankMaxLiters!.Value : 120.0;
                var liters = (int)Math.Ceiling(Math.Max(tank, 120.0));
                return new Plan(
                    new List<Step> { new(CarCommandKind.Fuel, liters) },
                    new Expectation(true, PitServiceFlags.Fuel, PitServiceFlags.Fuel, null, 0),
                    $"tanque cheio no box (até o limite do carro)");
            }

            case CarRequestKind.ClearFuel:
                return new Plan(
                    new List<Step> { new(CarCommandKind.ClearFuel, 0) },
                    new Expectation(true, PitServiceFlags.Fuel, 0, null, 0),
                    request.Description);

            case CarRequestKind.Tires:
            {
                var steps = new List<Step> { new(CarCommandKind.ClearTires, 0) };
                var bits = 0;
                if (request.Tires.HasFlag(TireSet.LeftFront)) { steps.Add(new(CarCommandKind.LeftFront, request.PressureKpa)); bits |= PitServiceFlags.LeftFront; }
                if (request.Tires.HasFlag(TireSet.RightFront)) { steps.Add(new(CarCommandKind.RightFront, request.PressureKpa)); bits |= PitServiceFlags.RightFront; }
                if (request.Tires.HasFlag(TireSet.LeftRear)) { steps.Add(new(CarCommandKind.LeftRear, request.PressureKpa)); bits |= PitServiceFlags.LeftRear; }
                if (request.Tires.HasFlag(TireSet.RightRear)) { steps.Add(new(CarCommandKind.RightRear, request.PressureKpa)); bits |= PitServiceFlags.RightRear; }

                return new Plan(steps, new Expectation(true, PitServiceFlags.TiresMask, bits, null, 0), request.Description);
            }

            case CarRequestKind.ClearTires:
                return new Plan(
                    new List<Step> { new(CarCommandKind.ClearTires, 0) },
                    new Expectation(true, PitServiceFlags.TiresMask, 0, null, 0),
                    request.Description);

            case CarRequestKind.TireCompound:
                return new Plan(
                    new List<Step> { new(CarCommandKind.TireCompound, request.CompoundIndex) },
                    new Expectation(false, 0, 0, null, 0),
                    request.Description);

            case CarRequestKind.FastRepairOn:
                return new Plan(
                    new List<Step> { new(CarCommandKind.FastRepair, 0) },
                    new Expectation(true, PitServiceFlags.FastRepair, PitServiceFlags.FastRepair, null, 0),
                    request.Description);

            case CarRequestKind.FastRepairOff:
                return new Plan(
                    new List<Step> { new(CarCommandKind.ClearFastRepair, 0) },
                    new Expectation(true, PitServiceFlags.FastRepair, 0, null, 0),
                    request.Description);

            case CarRequestKind.WindshieldOn:
                return new Plan(
                    new List<Step> { new(CarCommandKind.Windshield, 0) },
                    new Expectation(true, PitServiceFlags.Windshield, PitServiceFlags.Windshield, null, 0),
                    request.Description);

            case CarRequestKind.WindshieldOff:
                return new Plan(
                    new List<Step> { new(CarCommandKind.ClearWindshield, 0) },
                    new Expectation(true, PitServiceFlags.Windshield, 0, null, 0),
                    request.Description);

            case CarRequestKind.ClearAll:
                return new Plan(
                    new List<Step> { new(CarCommandKind.Clear, 0) },
                    new Expectation(true, PitServiceFlags.AllMask, 0, null, 0),
                    request.Description);

            default:
                reject = "Não reconheci esse comando de box.";
                return EmptyPlan();
        }
    }

    private static Plan EmptyPlan() => new(new List<Step>(), new Expectation(false, 0, 0, null, 0), "");

    private static string Capitalize(string text) =>
        string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private sealed record Pending(Expectation Expectation, DateTimeOffset Deadline, string Description);
}
