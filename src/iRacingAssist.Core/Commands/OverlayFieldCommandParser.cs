using iRacingAssist.Core.Config;

namespace iRacingAssist.Core.Commands;

public enum OverlayFieldAction
{
    None,
    Enable,
    Disable,
    Complete,
    Compact,
}

public sealed record OverlayFieldCommand(OverlayFieldAction Action, string FieldId = "");

/// <summary>
/// Comandos para escolher o que aparece na legenda (overlay): "mostra combustivel na legenda",
/// "tira incidentes da legenda", "legenda completa", "legenda compacta".
/// So reconhece frases que falam em "legenda"/"overlay" — o resto segue o fluxo normal.
/// </summary>
public static class OverlayFieldCommandParser
{
    private static readonly (string Id, string[] Keywords)[] FieldKeywords =
    {
        ("times", new[] { "tempos", "tempo da volta", "melhor volta", "delta" }),
        ("fuel", new[] { "combustivel", "gasolina", "litros", "autonomia" }),
        ("incidents", new[] { "incidente" }),
        ("relatives", new[] { "relativos", "relativo", "frente e tras", "carro da frente", "gap" }),
        ("answer", new[] { "resposta", "alerta" }),
        ("plan", new[] { "plano" }),
        ("lap", new[] { "volta", "posicao", "sessao", "lap" }),
    };

    private static readonly string[] OffWords = { "tira", "tirar", "esconde", "esconder", "desliga", "desligar", "remove", "remover", "sem ", "fora", "oculta", "nao quero" };

    public static OverlayFieldCommand Parse(string? text)
    {
        var t = IntentParser.Normalize(text);
        if (t.Length == 0) return new(OverlayFieldAction.None);
        if (!t.Contains("legenda", StringComparison.Ordinal) && !t.Contains("overlay", StringComparison.Ordinal))
        {
            return new(OverlayFieldAction.None);
        }

        if (t.Contains("completa", StringComparison.Ordinal) || t.Contains("com todos", StringComparison.Ordinal) || t.Contains("tudo", StringComparison.Ordinal) || t.Contains("todas", StringComparison.Ordinal))
        {
            return new(OverlayFieldAction.Complete);
        }

        if (t.Contains("compacta", StringComparison.Ordinal) || t.Contains("minima", StringComparison.Ordinal) || t.Contains("so o plano", StringComparison.Ordinal))
        {
            return new(OverlayFieldAction.Compact);
        }

        foreach (var (id, keywords) in FieldKeywords)
        {
            foreach (var word in keywords)
            {
                if (!t.Contains(word, StringComparison.Ordinal)) continue;
                var off = OffWords.Any(w => t.Contains(w, StringComparison.Ordinal));
                return new(off ? OverlayFieldAction.Disable : OverlayFieldAction.Enable, id);
            }
        }

        return new(OverlayFieldAction.None);
    }
}
