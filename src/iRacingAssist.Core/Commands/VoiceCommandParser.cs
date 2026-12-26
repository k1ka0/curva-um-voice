namespace iRacingAssist.Core.Commands;

/// <summary>Comandos de voz que controlam COMO o engenheiro fala (nao vao para o simulador).</summary>
public enum VoiceCommand
{
    None,
    Mute,
    StraightsOnly,
    Normal,

    /// <summary>Liga a legenda flutuante sobre o jogo (overlay).</summary>
    ShowOverlay,

    /// <summary>Desliga a legenda flutuante.</summary>
    HideOverlay,
}

/// <summary>Interpretador deterministico dos comandos de voz ("silencio", "fala so nas retas", "volta a falar").</summary>
public static class VoiceCommandParser
{
    private static readonly (VoiceCommand Command, string[] Phrases)[] Rules =
    {
        (VoiceCommand.HideOverlay, new[]
        {
            "esconde a legenda", "tira a legenda", "desliga a legenda", "esconde o overlay", "fecha a legenda",
            "oculta a legenda", "tira o overlay",
        }),
        (VoiceCommand.ShowOverlay, new[]
        {
            "mostra a legenda", "liga a legenda", "abre a legenda", "mostra o overlay", "liga o overlay",
            "mostra a sobreposicao", "mostra a legenda no jogo",
        }),
        (VoiceCommand.StraightsOnly, new[]
        {
            "so nas retas", "fala so nas retas", "fala apenas nas retas", "fala somente nas retas", "somente nas retas",
            "so em retas", "apenas nas retas", "fala so em reta",
        }),
        (VoiceCommand.Normal, new[]
        {
            "volta a falar", "pode falar", "fala normal", "fala de novo", "volta a responder", "voz normal",
            "modo normal", "fala tudo", "desmuta", "volta a voz",
        }),
        (VoiceCommand.Mute, new[]
        {
            "silencio", "para de falar", "cala a boca", "fica quieto", "fica quieta", "nao fala mais",
            "fique em silencio", "desliga a voz",
        }),
    };

    public static VoiceCommand Parse(string? text)
    {
        var normalized = IntentParser.Normalize(text);
        if (normalized.Length == 0) return VoiceCommand.None;

        foreach (var (command, phrases) in Rules)
        {
            foreach (var phrase in phrases)
            {
                if (normalized.Contains(phrase, StringComparison.Ordinal)) return command;
            }
        }

        return VoiceCommand.None;
    }
}
