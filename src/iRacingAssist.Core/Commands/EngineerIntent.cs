namespace iRacingAssist.Core.Commands;

public enum EngineerIntent
{
    Unknown,
    GetFuelLevel,
    GetAutonomy,

    /// <summary>Consumo medio por volta (o "quanto estou gastando").</summary>
    GetConsumption,
    CanFinishRace,
    GetFuelToEnd,

    /// <summary>Quanto economizar por volta para terminar sem parar.</summary>
    FuelSaving,

    /// <summary>Onde estou perdendo tempo (comparacao da ultima volta com a melhor).</summary>
    WhereLosingTime,

    /// <summary>Volta ideal pela soma dos melhores setores.</summary>
    IdealLap,

    /// <summary>Melhor volta guardada neste circuito com este carro.</summary>
    GetBestLapHistory,

    /// <summary>Consumo medio guardado com este carro.</summary>
    GetFuelHistory,

    /// <summary>Relatorio do que ja rodou nesta sessao (melhor volta, ideal, consumo).</summary>
    GetSessionReport,
    GetLapTimes,
    GetSessionInfo,
    GetPosition,
    GetBoxStatus,
    Help,

    /// <summary>Plano de corrida: paradas, janela da proxima parada e quanto colocar (corrida longa).</summary>
    GetRacePlan,

    /// <summary>Tem carro do lado? (CarLeftRight da SDK).</summary>
    GetSide,

    /// <summary>Quem esta na frente / distancia e gap para o carro da frente.</summary>
    GetCarAhead,

    /// <summary>Quem esta atras / distancia e gap para o carro de tras.</summary>
    GetCarBehind,

    /// <summary>Lider e lider da classe.</summary>
    GetLeader,

    /// <summary>Incidentes da sessao e limite.</summary>
    GetIncidents,

    /// <summary>Tempo de reparo (obrigatorio/opcional) e guincho.</summary>
    GetRepair,

    /// <summary>Coach de uma curva: "o que eu faco na curva 4?" (o numero vem da frase, no CommandRouter).</summary>
    AskCorner,

    /// <summary>Meta da sessao (volta ideal por setores) e quanto falta.</summary>
    AskGoal,

    /// <summary>Comando de box resolvido por CarCommandParser e entregue ao dispatcher.</summary>
    CarCommand,

    /// <summary>Mensagem de chat (atalho AutoChatStr) resolvida pela biblioteca de macros.</summary>
    ChatCommand,

    /// <summary>Nao existe comando documentado na SDK (farol, limpador...).</summary>
    VehicleControlUnsupported,
}
