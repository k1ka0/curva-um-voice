namespace iRacingAssist.Core.Commands;

/// <summary>Pergunta que o engenheiro entende (frase de exemplo + o que responde).</summary>
public sealed record QuestionItem(EngineerIntent Intent, string Phrase, string Description);

/// <summary>Comando de box/chat (frase de exemplo + o que marca).</summary>
public sealed record ActionItem(string Kind, string Phrase, string Description);

/// <summary>Tudo que dá para falar/digitar no app, em grupos — usado pela janela "Comandos válidos".</summary>
public sealed record CommandCatalogData(
    IReadOnlyList<QuestionItem> Questions,
    IReadOnlyList<ActionItem> BoxCommands,
    IReadOnlyList<ActionItem> SdkCommands,
    IReadOnlyList<ActionItem> AppCommands,
    IReadOnlyList<ActionItem> VoiceCommands,
    IReadOnlyList<ActionItem> CoachCommands,
    IReadOnlyList<ActionItem> ChatCommands,
    IReadOnlyList<string> Limitations);

public static class CommandCatalog
{
    public static IReadOnlyList<QuestionItem> Questions { get; } = new QuestionItem[]
    {
        new(EngineerIntent.GetFuelLevel, "quanto de combustível tenho?", "Combustível no tanque agora."),
        new(EngineerIntent.GetAutonomy, "quantas voltas consigo?", "Autonomia em voltas com esse combustível."),
        new(EngineerIntent.GetConsumption, "quanto estou gastando?", "Consumo por volta (média recente)."),
        new(EngineerIntent.GetFuelToEnd, "quanto falta de combustível?", "Combustível necessário para terminar a corrida."),
        new(EngineerIntent.CanFinishRace, "dá para terminar?", "Se a autonomia cobre as voltas restantes."),
        new(EngineerIntent.FuelSaving, "quanto preciso economizar?", "Quanto economizar por volta e por quanto tempo."),
        new(EngineerIntent.WhereLosingTime, "onde estou perdendo tempo?", "Compara seus setores com a melhor volta e aponta o setor mais fraco."),
        new(EngineerIntent.IdealLap, "qual a volta ideal?", "Soma dos melhores setores."),
        new(EngineerIntent.GetBestLapHistory, "melhor volta aqui", "Recorde guardado no histórico para esta pista e carro."),
        new(EngineerIntent.GetFuelHistory, "consumo médio desse carro", "Consumo médio guardado no histórico."),
        new(EngineerIntent.GetLapTimes, "qual meu melhor tempo?", "Última e melhor volta da sessão."),
        new(EngineerIntent.GetSessionReport, "como foi minha corrida?", "Resumo da sessão: voltas, melhor volta, setor mais fraco."),
        new(EngineerIntent.GetSessionInfo, "que sessão é essa?", "Sessão, pista, carro e volta atual."),
        new(EngineerIntent.GetPosition, "qual minha posição?", "Posição e total de carros."),
        new(EngineerIntent.GetBoxStatus, "o que está marcado no box?", "Serviços marcados no box (combustível, pneus, reparo...)."),
        new(EngineerIntent.GetRacePlan, "como está o plano?", "Corrida longa: quantas paradas, janela da próxima parada e quanto colocar em cada uma."),
        new(EngineerIntent.GetSide, "tem carro do meu lado?", "Carro à esquerda, à direita ou dos dois lados (dados CarLeftRight do SDK)."),
        new(EngineerIntent.GetCarAhead, "quem está na minha frente?", "Carro da frente: nome, número, distância em metros e gap em segundos."),
        new(EngineerIntent.GetCarBehind, "quem está atrás de mim?", "Carro de trás: nome, número, distância em metros e gap em segundos."),
        new(EngineerIntent.GetLeader, "quanto estou do líder?", "Líder da corrida e líder da sua classe, com o gap."),
        new(EngineerIntent.GetIncidents, "quantos incidentes eu tenho?", "Incidentes da sessão e quanto falta para o limite."),
        new(EngineerIntent.GetRepair, "quanto tempo de reparo?", "Reparo obrigatório/opcional no box e tempo de guincho."),
        new(EngineerIntent.AskCorner, "o que eu faço na curva 4?", "Coach da curva: compara com a sua melhor volta (freada, ápice, saída, tempo do trecho) e dá uma dica priorizada. Troque o 4 pelo número da curva; vale também 'como estou na curva 12?'."),
        new(EngineerIntent.AskGoal, "qual a minha meta?", "Meta da sessão (volta ideal por setores, nunca acima do seu melhor) e quanto falta; cita as curvas onde ainda dá para ganhar."),
        new(EngineerIntent.Help, "ajuda", "Resumo do que dá para perguntar."),
    };

    public static IReadOnlyList<ActionItem> BoxCommands { get; } = new ActionItem[]
    {
        new("FuelExact", "coloca 30 litros no box", "Marca o combustível exato (pode falar o número em palavras: \"trinta\" ou \"trinta e cinco\")."),
        new("FuelToFinish", "abastece até o fim", "Marca o combustível necessário para terminar."),
        new("FillTank", "enche o tanque", "Marca tanque cheio."),
        new("ClearFuel", "tira o combustível", "Desmarca o abastecimento."),
        new("Tires", "troca os pneus", "Marca a troca dos 4 pneus."),
        new("Tires", "troca os pneus dianteiros", "Só os dianteiros (vale traseiros, esquerda, direita ou um pneu só: \"pneu dianteiro esquerdo\")."),
        new("ClearTires", "não troca os pneus", "Desmarca a troca de pneus."),
        new("TireCompound", "pneu de chuva", "Seleciona o composto de chuva (o app avisa que não consegue confirmar o composto)."),
        new("TireCompound", "pneu seco", "Seleciona o composto seco/slick."),
        new("FastRepairOn", "ativa o reparo rápido", "Marca o reparo rápido."),
        new("FastRepairOff", "desmarca o reparo rápido", "Desmarca o reparo rápido."),
        new("WindshieldOn", "limpa o para-brisa", "Marca a limpeza de para-brisa."),
        new("WindshieldOff", "tira a limpeza do para-brisa", "Desmarca a limpeza de para-brisa."),
        new("ClearAll", "limpa tudo", "Desmarca todos os serviços do box."),
    };

    /// <summary>Comandos oficiais do SDK que nao passam pelo box nem pelo chat.</summary>
    public static IReadOnlyList<ActionItem> SdkCommands { get; } = new ActionItem[]
    {
        new("TelemetryStart", "começa a gravar a telemetria", "Inicia a gravação de telemetria do iRacing (arquivo .ibt) — comando TelemCommand do SDK."),
        new("TelemetryStop", "para de gravar a telemetria", "Encerra a gravação do arquivo .ibt (TelemCommand stop)."),
        new("ReloadTextures", "recarrega as texturas", "Recarrega pinturas/skins dos carros (ReloadTextures do SDK) — útil quando a livery não carrega."),
    };

    /// <summary>Comandos do proprio app (nao vao direto para o SDK).</summary>
    public static IReadOnlyList<ActionItem> AppCommands { get; } = new ActionItem[]
    {
        new("ApplyRacePlan", "aplica o plano no box", "Marca a próxima parada com o combustível do plano e re-marca depois de cada parada (precisa de \"APLICAR PLANO NO BOX\" ligado em Configuração)."),
        new("ShowOverlay", "mostra a legenda", "Liga a legenda flutuante sobre o jogo (overlay transparente, sempre no topo, não rouba o foco): linha do plano, última resposta/alerta e status. Pode ser arrastada com o mouse."),
        new("HideOverlay", "esconde a legenda", "Desliga a legenda flutuante. Também: \"liga a legenda\" / \"tira a legenda\"."),
        new("OverlayShowField", "mostra combustível na legenda", "Liga um campo ao vivo na legenda: plano, resposta, combustível, tempos, volta/posição, relativos ou incidentes."),
        new("OverlayHideField", "tira incidentes da legenda", "Desliga um campo da legenda. Também: \"legenda sem incidentes\"."),
        new("OverlayCompact", "legenda compacta", "Deixa só o plano e a última resposta na legenda. \"Legenda completa\" liga todos os campos."),
    };

    /// <summary>Comandos de voz que controlam como o engenheiro fala (silencio, so nas retas, normal).</summary>
    public static IReadOnlyList<ActionItem> VoiceCommands { get; } = new ActionItem[]
    {
        new("MuteVoice", "silêncio", "O engenheiro para de falar por conta própria; avisos críticos continuam (conforme \"AVISOS CRÍTICOS NO SILÊNCIO\" em Configuração)."),
        new("StraightsOnlyVoice", "fala só nas retas", "Só fala quando o carro está em linha reta; avisos críticos falam na hora."),
        new("NormalVoice", "volta a falar", "Volta ao normal: responde e avisa como antes."),
    };

    /// <summary>Comandos do coach por curva: silenciar/voltar uma curva ("essa curva é meu jeito").</summary>
    public static IReadOnlyList<ActionItem> CoachCommands { get; } = new ActionItem[]
    {
        new("MuteCorner", "para de corrigir a curva 4", "O coach para de avisar/corrigir essa curva (no treino) e ela sai das sugestões; fica guardado por pista. Também vale \"essa curva é do meu jeito\"."),
        new("UnmuteCorner", "volta a corrigir a curva 4", "O coach volta a corrigir a curva. \"limpa as curvas\" libera todas de uma vez."),
    };

    /// <summary>Frases sociais que disparam um atalho de chat do app.ini (descrição mostra o texto do atalho).</summary>
    private static readonly (ChatMacroKind Kind, string Phrase)[] ChatExamples =
    {
        (ChatMacroKind.PittingIn, "vou entrar no pit"),
        (ChatMacroKind.PittingOut, "vou sair do pit"),
        (ChatMacroKind.PassLeft, "passa pela esquerda"),
        (ChatMacroKind.PassRight, "passa pela direita"),
        (ChatMacroKind.Sorry, "desculpa"),
        (ChatMacroKind.Thanks, "obrigado"),
        (ChatMacroKind.YoureWelcome, "de nada"),
        (ChatMacroKind.GoodLuck, "boa sorte"),
        (ChatMacroKind.GoodRace, "boa corrida"),
        (ChatMacroKind.Ok, "manda ok"),
    };

    public static IReadOnlyList<string> Limitations { get; } = new[]
    {
        "Não controla o carro: direção, freio, acelerador, embreagem, câmbio, faróis e limpadores ficam com o piloto.",
        "Só usa a telemetria oficial (leitura) e os comandos de pit/chat do broadcast; não altera nada do jogo.",
        "Comandos de box mudam o que está marcado no box — quem executa é o iRacing, e o app confirma pela telemetria.",
        "O composto de pneu (seco/chuva) não tem confirmação pela telemetria; o app avisa quando você pede.",
        "Frase fora do vocabulário: com a IA ligada ela tenta entender; senão o app pede para reformular.",
        "O plano de corrida é por combustível/tempo (tanque, consumo, voltas restantes, custo de parada); desgaste de pneu não entra porque a telemetria não expõe.",
    };

    public static CommandCatalogData Build(ChatMacroLibrary? macros = null)
    {
        var chat = new List<ActionItem>();
        foreach (var (kind, phrase) in ChatExamples)
        {
            var slot = macros?.FindMacro(kind);
            var text = slot is null ? null : macros!.TextOf(slot.Value);
            var description = text is null
                ? "sem atalho configurado no app.ini para esta mensagem"
                : $"manda no chat: \"{text}\" (atalho do app.ini)";
            chat.Add(new ActionItem(kind.ToString(), phrase, description));
        }

        return new CommandCatalogData(Questions, BoxCommands, SdkCommands, AppCommands, VoiceCommands, CoachCommands, chat, Limitations);
    }

    /// <summary>Filtra os itens pelo termo (sem acento/caixa). Termo vazio devolve tudo.</summary>
    public static IReadOnlyList<QuestionItem> Filter(IReadOnlyList<QuestionItem> items, string? term) =>
        FilterCore(items, term, i => i.Phrase + " " + i.Description + " " + i.Intent);

    public static IReadOnlyList<ActionItem> Filter(IReadOnlyList<ActionItem> items, string? term) =>
        FilterCore(items, term, i => i.Phrase + " " + i.Description + " " + i.Kind);

    private static IReadOnlyList<T> FilterCore<T>(IReadOnlyList<T> items, string? term, Func<T, string> haystack)
    {
        var needle = IntentParser.Normalize(term);
        if (needle.Length == 0) return items;
        return items.Where(i => IntentParser.Normalize(haystack(i)).Contains(needle, StringComparison.Ordinal)).ToList();
    }
}
