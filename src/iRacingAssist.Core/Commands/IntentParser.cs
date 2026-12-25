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
        (EngineerIntent.GetRacePlan, new[] { "como esta o plano", "como esta o planejamento", "qual o plano", "qual e o plano",
            "plano de corrida", "meu plano", "meu planejamento", "planejamento", "quantas paradas", "quantas paradas faltam",
            "quantas paradas vou fazer", "quantas paradas preciso", "quando eu paro", "quando devo parar", "quando tenho que parar", "quando vou parar",
            "proxima parada", "janela de parada", "janela da parada", "quanto coloco no proximo pit", "quanto por no proximo pit",
            "quanto poe no proximo pit", "estrategia", "estrategia da corrida", "como eu termino a corrida", "como terminar a corrida" }),
        (EngineerIntent.CanFinishRace, new[] { "consigo terminar", "da para terminar", "da pra terminar", "vou terminar", "termino a corrida", "consigo chegar no fim", "da para chegar no fim", "preciso abastecer", "preciso parar", "tenho que parar", "vou precisar abastecer", "vou ter que parar", "preciso parar no box", "vou precisar parar" }),
        (EngineerIntent.GetSessionReport, new[] { "relatorio", "como foi minha corrida", "como foi a corrida", "resumo da corrida", "resumo da sessao", "como estou indo", "balanco da corrida" }),
        (EngineerIntent.WhereLosingTime, new[] { "onde estou perdendo tempo", "onde perco tempo", "perco tempo", "onde estou perdendo", "onde perdi tempo", "o que estou fazendo de errado", "onde posso melhorar", "onde estou lento", "ponto fraco", "por que estou lento", "porque estou lento", "comparar voltas", "comparar minha volta", "comparar a ultima volta", "meus setores", "como estao meus setores" }),
        (EngineerIntent.IdealLap, new[] { "volta ideal", "melhor volta possivel", "soma dos melhores setores", "volta perfeita" }),
        (EngineerIntent.GetBestLapHistory, new[] { "melhor volta nesse circuito", "melhor volta neste circuito", "melhor volta na pista", "melhor volta de sempre", "melhor volta aqui", "recorde", "melhor volta guardada", "melhor volta salva" }),
        (EngineerIntent.GetFuelHistory, new[] { "consumo medio com esse carro", "consumo medio desse carro", "consumo medio na pista", "consumo medio nesse circuito", "consumo medio com o carro", "consumo medio historico", "meu consumo medio", "consumo medio guardado" }),
        (EngineerIntent.FuelSaving, new[] { "economizar", "economia", "economizo", "poupando", "poupar", "poupo" }),
        (EngineerIntent.GetConsumption, new[] { "quanto estou gastando", "quanto eu gasto", "quanto gasto", "estou gastando", "qual o consumo", "consumo por volta", "meu consumo", "media de consumo", "quanto de combustivel por volta" }),
        (EngineerIntent.GetFuelToEnd, new[] { "quanto falta de combustivel", "quanto preciso", "quanto vou precisar", "quanto de combustivel para terminar", "quanto falta para o fim", "combustivel para terminar", "quanto colocar", "quanto por no tanque", "quanto adicionar", "quanto devo adicionar", "quanto economizar" }),
        (EngineerIntent.GetAutonomy, new[] { "quantas voltas", "autonomia", "da para fazer quantas", "da pra fazer quantas", "quantas voltas consigo", "quantas voltas da", "ate onde eu vou", "quanto ainda ando" }),
        (EngineerIntent.GetLapTimes, new[] { "melhor volta", "ultima volta", "meu tempo", "tempo da volta", "meu melhor tempo", "qual o tempo", "quanto foi a volta", "volta rapida" }),
        (EngineerIntent.GetPosition, new[] { "minha posicao", "qual posicao", "em que posicao", "em qual posicao", "qual minha colocacao", "colocacao" }),
        (EngineerIntent.GetBoxStatus, new[] { "o que esta marcado", "o que tem no box", "o que eu marquei", "box marcado", "quais servicos", "que servicos", "tem no box", "marcado no box", "o que esta no box", "o que ta marcado" }),
        (EngineerIntent.GetSessionInfo, new[] { "que sessao", "qual sessao", "tipo de sessao", "qual circuito", "que circuito", "qual pista", "que pista", "que carro", "qual carro", "sessao atual", "que volta" }),
        (EngineerIntent.VehicleControlUnsupported, new[] { "farol", "farois", "limpador", "pisca" }),
        (EngineerIntent.GetFuelLevel, new[] { "combustivel", "gasolina", "quantos litros", "nivel de combustivel", "no tanque" }),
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
