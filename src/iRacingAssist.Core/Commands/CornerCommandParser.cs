using iRacingAssist.Core.Coaching;

namespace iRacingAssist.Core.Commands;

/// <summary>Comandos sobre o coach de curvas: silenciar/voltar uma curva ("essa curva e meu jeito") ou limpar.</summary>
public enum CornerCommand
{
    None,
    Mute,
    Unmute,
    Clear,
}

public static class CornerCommandParser
{
    private static readonly string[] ClearPhrases =
    {
        "limpa as curvas", "limpar as curvas", "corrige todas as curvas", "volta a corrigir todas",
        "remove as curvas ignoradas", "limpa o coach", "reseta as curvas",
    };

    private static readonly string[] MutePhrases =
    {
        "para de corrigir", "nao corrige", "nao quero dica", "nao me fala da", "nao me fala sobre",
        "nao fala mais da", "nao fala mais sobre", "ignora a curva", "tira a curva", "essa curva e meu jeito",
        "essa curva e do meu jeito", "e meu jeito", "e do meu jeito", "nao mexe na curva",
    };

    private static readonly string[] UnmutePhrases =
    {
        "volta a corrigir", "volta a falar da", "volta a falar sobre", "pode corrigir", "corrige a curva",
        "desmarca a curva", "nao ignora", "para de ignorar", "corrige de novo",
    };

    public static CornerCommand Parse(string? text, out int corner)
    {
        corner = 0;
        var normalized = IntentParser.Normalize(text);
        if (normalized.Length == 0) return CornerCommand.None;

        foreach (var phrase in ClearPhrases)
        {
            if (normalized.Contains(phrase, StringComparison.Ordinal)) return CornerCommand.Clear;
        }

        if (!normalized.Contains("curva", StringComparison.Ordinal)) return CornerCommand.None;

        foreach (var phrase in MutePhrases)
        {
            if (!normalized.Contains(phrase, StringComparison.Ordinal)) continue;
            CornerQuery.TryParseCorner(text, out corner);   // 0 = nao disse qual
            return CornerCommand.Mute;
        }

        foreach (var phrase in UnmutePhrases)
        {
            if (!normalized.Contains(phrase, StringComparison.Ordinal)) continue;
            CornerQuery.TryParseCorner(text, out corner);
            return CornerCommand.Unmute;
        }

        return CornerCommand.None;
    }
}
