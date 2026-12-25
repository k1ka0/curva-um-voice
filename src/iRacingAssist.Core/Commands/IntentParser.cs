using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace iRacingAssist.Core.Commands;

/// <summary>
/// Interpretador deterministico de comandos em pt-BR. Primeiro mecanismo do
/// hibrido: nao depende de LLM e cobre as perguntas operacionais do dia a dia.
/// </summary>
public static class IntentParser
{
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    private static readonly (EngineerIntent Intent, string[] Any)[] Rules =
    {
        (EngineerIntent.Help, new[] { "ajuda", "o que voce faz", "o que voce sabe", "quais comandos", "comandos" }),
        (EngineerIntent.CanFinishRace, new[] { "consigo terminar", "da para terminar", "da pra terminar", "vou terminar", "termino a corrida", "consigo chegar no fim", "da para chegar no fim", "preciso abastecer", "preciso parar", "tenho que parar", "vou precisar abastecer" }),
        (EngineerIntent.GetFuelToEnd, new[] { "quanto falta de combustivel", "quanto preciso", "quanto vou precisar", "quanto de combustivel para terminar", "quanto falta para o fim", "combustivel para terminar", "quanto colocar", "quanto por no tanque", "quanto adicionar", "quanto devo adicionar" }),
        (EngineerIntent.GetAutonomy, new[] { "quantas voltas", "autonomia", "da para fazer quantas", "da pra fazer quantas", "quantas voltas consigo", "quantas voltas da", "ate onde eu vou", "quanto ainda ando" }),
        (EngineerIntent.GetLapTimes, new[] { "melhor volta", "ultima volta", "meu tempo", "tempo da volta", "meu melhor tempo", "qual o tempo", "quanto foi a volta", "volta rapida" }),
        (EngineerIntent.GetPosition, new[] { "minha posicao", "qual posicao", "em que posicao", "em qual posicao", "qual minha colocacao", "colocacao" }),
        (EngineerIntent.GetSessionInfo, new[] { "que sessao", "qual sessao", "tipo de sessao", "qual circuito", "que circuito", "qual pista", "que pista", "que carro", "qual carro", "sessao atual", "que volta" }),
        (EngineerIntent.PitCommandUnsupported, new[] { "no proximo pit", "no pit", "box", "pneu", "pneus", "coloca ", "bota ", "poe ", "abastec", "reparo", "troca ", "trocar", "remove o", "adicionar", "adiciona" }),
        (EngineerIntent.VehicleControlUnsupported, new[] { "farol", "farois", "limpador", "para brisa", "parabrisa", "pisca" }),
        (EngineerIntent.GetFuelLevel, new[] { "combustivel", "gasolina", "quantos litros", "quantos litros tenho", "nivel de combustivel", "litros", "tanque" }),
    };

    public static EngineerIntent Parse(string? text)
    {
        var normalized = Normalize(text);
        if (normalized.Length == 0) return EngineerIntent.Unknown;

        foreach (var (intent, phrases) in Rules)
        {
            foreach (var phrase in phrases)
            {
                if (normalized.Contains(phrase, StringComparison.Ordinal))
                {
                    return intent;
                }
            }
        }

        return EngineerIntent.Unknown;
    }

    /// <summary>Minusculas, sem acentos e sem pontuacao, para comparar frases faladas.</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        var builder = new StringBuilder(text.Length);
        var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch)) builder.Append(ch);
            else builder.Append(' ');
        }

        return Spaces.Replace(builder.ToString(), " ").Trim();
    }
}
