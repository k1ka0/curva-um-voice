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

    /// <summary>Comando de box resolvido por CarCommandParser e entregue ao dispatcher.</summary>
    CarCommand,

    /// <summary>Mensagem de chat (atalho AutoChatStr) resolvida pela biblioteca de macros.</summary>
    ChatCommand,

    /// <summary>Nao existe comando documentado na SDK (farol, limpador...).</summary>
    VehicleControlUnsupported,
}
