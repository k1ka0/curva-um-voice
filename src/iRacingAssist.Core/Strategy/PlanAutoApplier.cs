using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Strategy;

/// <summary>
/// Aplica o plano de corrida no box: ao ser armado (piloto aceitou o plano ou pediu "aplica o
/// plano no box"), envia o combustivel da proxima parada pelo broadcast oficial de pit e
/// re-marca a parada seguinte depois de cada abastecimento. Comandos manuais do piloto
/// pausam a aplicacao automatica (ele pode rearmar quando quiser).
/// </summary>
public sealed class PlanAutoApplier
{
    private readonly PitCommandDispatcher _dispatcher;
    private readonly Func<RaceEngineerState> _state;

    private DateTimeOffset _lastSentAt = DateTimeOffset.MinValue;
    private int _lastSentFuel = -1;

    private static readonly HashSet<CarRequestKind> BoxKinds = new()
    {
        CarRequestKind.FuelExact, CarRequestKind.FuelToFinish, CarRequestKind.FillTank, CarRequestKind.ClearFuel,
        CarRequestKind.Tires, CarRequestKind.ClearTires, CarRequestKind.ClearAll,
    };

    public PlanAutoApplier(PitCommandDispatcher dispatcher, Func<RaceEngineerState> state)
    {
        _dispatcher = dispatcher;
        _state = state;
    }

    /// <summary>Ligado nas Configuracoes: aceitar o plano ja marca o box sozinho.</summary>
    public bool AutoApplyEnabled { get; set; }

    /// <summary>Marcar tambem os 4 pneus em cada parada.</summary>
    public bool MarkTires { get; set; }

    /// <summary>Verdadeiro depois que o piloto aceitou o plano (ou pediu para aplicar) e nao pausou.</summary>
    public bool Armed { get; private set; }

    /// <summary>Mensagens curtas para o piloto falar (ex.: "Proxima parada ja marcada: 44 litros.").</summary>
    public event Action<string>? Announced;

    /// <summary>Arma a aplicacao e marca a proxima parada conforme o plano. Devolve false se nao foi possivel.</summary>
    public bool TryArm(out string message)
    {
        message = "";
        if (!AutoApplyEnabled)
        {
            message = "A aplicação automática do plano está desligada. Ligue \"APLICAR PLANO NO BOX\" em Configuração.";
            return false;
        }

        var state = _state();
        if (state.Telemetry.Mode == SourceMode.Disconnected)
        {
            message = "Sem conexão com o iRacing — não marquei o box.";
            return false;
        }

        if (!PitCommandDispatcher.DriverInCar(state.Telemetry))
        {
            message = "Preciso te ver dentro do carro para marcar o box.";
            return false;
        }

        if (!state.Plan.Available)
        {
            message = $"Ainda não consigo aplicar o plano: {state.Plan.UnavailableReason}.";
            return false;
        }

        Armed = true;
        _lastSentFuel = -1;
        _lastSentAt = DateTimeOffset.MinValue;
        var sent = SendNext(firstTime: true);
        if (sent.Length > 0)
        {
            message = sent;
            return true;
        }

        message = state.Plan.StopsPlanned == 0
            ? "O plano não tem paradas por combustível — nada para marcar no box."
            : "O box já está marcado conforme o plano.";
        return true;
    }

    public void Disarm()
    {
        Armed = false;
    }

    /// <summary>Comando de box dado manualmente pelo piloto: respeita e pausa a aplicacao automatica.</summary>
    public void OnManualCommand(CarRequestKind kind)
    {
        if (!Armed || !BoxKinds.Contains(kind)) return;
        Armed = false;
        Announced?.Invoke("Pausei a aplicação automática do plano: você comandou o box na mão. Para reativar, diga: aplica o plano no box.");
    }

    /// <summary>Chamado a cada leitura de telemetria: reaplica o plano quando o box ficou fora do planejado.</summary>
    public void OnSnapshot(TelemetrySnapshot snapshot)
    {
        if (!Armed) return;
        if (!AutoApplyEnabled)
        {
            Armed = false;
            return;
        }

        if (snapshot.Mode == SourceMode.Disconnected) return;
        if (!PitCommandDispatcher.DriverInCar(snapshot) || snapshot.OnPitRoad) return;

        var sent = SendNext(firstTime: false);
        if (sent.Length > 0) Announced?.Invoke(sent);
    }

    /// <summary>Envia o combustivel (e pneus, se configurado) da proxima parada quando o box diverge do plano.</summary>
    private string SendNext(bool firstTime)
    {
        var state = _state();
        var plan = state.Plan;
        if (!plan.Available || plan.NextFuelLiters is not { } want) return "";

        var snapshot = state.Telemetry;
        var currentFuel = snapshot.PitSvcFuelLiters ?? 0;
        // com algo ja marcado, so reenvia quando a diferenca for relevante (evita re-marcar por 1 L a cada volta)
        var tolerance = Math.Max(1.5, want * 0.05);
        var needFuel = currentFuel <= 0.01 ? want > 0 : Math.Abs(currentFuel - want) > tolerance;

        var flags = snapshot.PitSvcFlags ?? 0;
        var tiresMarked = (flags & PitServiceFlags.TiresMask) == PitServiceFlags.TiresMask;
        var needTires = MarkTires && !needFuel && !tiresMarked;   // pneus so junto (ou quando o combustivel ja esta certo)

        if (!needFuel && !needTires) return "";
        if (!firstTime && needFuel && want == _lastSentFuel && (DateTimeOffset.Now - _lastSentAt).TotalSeconds < 8) return "";

        var previousFuel = _lastSentFuel;
        var sentFuel = false;
        var sentTires = false;

        if (needFuel)
        {
            var fuelFeedback = _dispatcher.Execute(new CarRequest
            {
                Kind = CarRequestKind.FuelExact,
                Liters = want,
                Description = $"{want} litros no box",
            });
            sentFuel = fuelFeedback.State is CommandState.Sent or CommandState.Confirmed;
            if (sentFuel)
            {
                _lastSentFuel = want;
                _lastSentAt = DateTimeOffset.Now;
            }
        }

        if (MarkTires && (needFuel && sentFuel || needTires))
        {
            var tiresFeedback = _dispatcher.Execute(new CarRequest
            {
                Kind = CarRequestKind.Tires,
                Tires = TireSet.All,
                Description = "troca dos 4 pneus",
            });
            sentTires = tiresFeedback.State is CommandState.Sent or CommandState.Confirmed;
        }

        if (!sentFuel && !sentTires) return "";
        if (firstTime)
        {
            var text = $"Próxima parada já marcada: {want} litros";
            if (sentTires) text += " e troca dos 4 pneus";
            return text + ".";
        }

        if (sentFuel && want != previousFuel)
        {
            return $"Atualizei a próxima parada: {want} litros" + (sentTires ? " e troca dos 4 pneus" : "") + ".";
        }

        return sentTires ? "Pneus marcados para a próxima parada." : "";
    }
}
