using iRacingAssist.Core.Commands;

namespace iRacingAssist.Core.Coaching;

/// <summary>Extrai o numero da curva de uma frase ("... na curva 4", "curva doze", "corrige a curva 7").</summary>
public static class CornerQuery
{
    private static readonly Dictionary<string, int> Words = new(StringComparer.Ordinal)
    {
        ["um"] = 1, ["uma"] = 1, ["dois"] = 2, ["duas"] = 2, ["tres"] = 3, ["quatro"] = 4, ["cinco"] = 5,
        ["seis"] = 6, ["sete"] = 7, ["oito"] = 8, ["nove"] = 9, ["dez"] = 10, ["onze"] = 11, ["doze"] = 12,
        ["treze"] = 13, ["quatorze"] = 14, ["catorze"] = 14, ["quinze"] = 15, ["dezesseis"] = 16,
        ["dezessete"] = 17, ["dezoito"] = 18, ["dezenove"] = 19, ["vinte"] = 20, ["vinte e um"] = 21,
        ["vinte e dois"] = 22, ["vinte e tres"] = 23, ["vinte e quatro"] = 24, ["vinte e cinco"] = 25,
    };

    public static bool TryParseCorner(string? text, out int corner)
    {
        corner = 0;
        var normalized = IntentParser.Normalize(text);
        if (normalized.Length == 0) return false;
        var tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var at = Array.IndexOf(tokens, "curva");
        if (at < 0) at = Array.IndexOf(tokens, "curvas");
        if (at >= 0)
        {
            // "curva 4" / "curva quatro" / "curva numero 4" / "curva vinte e dois"
            var start = at + 1;
            if (start < tokens.Length && tokens[start] is "numero" or "n") start++;
            if (start < tokens.Length && TryToken(tokens, start, out var c)) { corner = c; return true; }
        }

        for (var i = 0; i < tokens.Length; i++)
        {
            if (!TryToken(tokens, i, out var c)) continue;
            // ignora numeros que claramente pertencem a outra coisa
            if (i > 0 && tokens[i - 1] is "volta" or "voltas" or "litros" or "litro" or "carro" or "segundos" or "metros" or "km" or "ponto" or "porcento") continue;
            corner = c;
            return true;
        }

        return false;
    }

    private static bool TryToken(string[] tokens, int index, out int value)
    {
        value = 0;
        var token = tokens[index];
        if (int.TryParse(token, out var n))
        {
            if (n is < 1 or > 30) return false;
            value = n;
            return true;
        }

        // palavras compostas ("vinte e dois")
        for (var len = Math.Min(3, tokens.Length - index); len >= 1; len--)
        {
            var phrase = string.Join(" ", tokens, index, len).Replace("sete treze", "dezessete").Replace("sete oito", "dezoito").Replace("sete nove", "dezenove");
            if (Words.TryGetValue(phrase, out var w))
            {
                value = w;
                return true;
            }
        }

        return false;
    }
}
