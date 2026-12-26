namespace iRacingAssist.Core.Commands;

/// <summary>Comandos de voz que controlam COMO o engenheiro fala (nao vao para o simulador).</summary>
public enum VoiceCommand
{
    None,
    Mute,
    StraightsOnly,
    Normal,
}

/// <summary>Interpretador deterministico dos comandos de voz ("silencio", "fala so nas retas", "volta a falar").</summary>
public static class VoiceCommandParser
{
    private static readonly (VoiceCommand Command, string[] Phrases)[] Rules =
    {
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
