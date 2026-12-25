using System.Globalization;
using System.Text.RegularExpressions;

namespace iRacingAssist.Core.Commands;

/// <summary>
/// Interpretador deterministico dos comandos de box e de chat (sem LLM).
/// Recebe a frase falada/digitada, devolve o pedido estruturado. Nunca executa nada.
/// </summary>
public static class CarCommandParser
{
    private static readonly Regex FuelWithVerb = new(
        @"(coloca|colocar|bota|botar|poe|por|adiciona|adicionar|abastece|abastecer|manda|mete|joga|poem)\s+(\d+)\s*(litros|l)?\b",
        RegexOptions.Compiled);

    private static readonly Regex FuelWithTarget = new(
        @"(\d+)\s*(litros|l)\s+(no|pro|para o|para o proximo|no proximo)\s*(box|pit|pit stop)",
        RegexOptions.Compiled);

    private static readonly (ChatMacroKind Kind, string[] Phrases)[] ChatRules =
    {
        (ChatMacroKind.PittingIn, new[] { "vou entrar no pit", "entrando no pit", "vou entrar no box", "entrando no box", "vou pro pit", "vou para o pit", "indo para o pit", "vou parar no box", "vou parar no pit", "vou entrar no pitting" }),
        (ChatMacroKind.PittingOut, new[] { "vou sair do pit", "saindo do pit", "vou sair do box", "saindo do box", "vou sair do pitting", "saindo do pitting" }),
        (ChatMacroKind.PassLeft, new[] { "passa pela esquerda", "passa de esquerda", "passa por fora" }),
        (ChatMacroKind.PassRight, new[] { "passa pela direita", "passa de direita", "passa por dentro" }),
        (ChatMacroKind.Sorry, new[] { "desculpa", "foi mal", "me desculpa", "perdao" }),
        (ChatMacroKind.Thanks, new[] { "obrigado", "obrigada", "valeu", "brigado", "agradece" }),
        (ChatMacroKind.YoureWelcome, new[] { "de nada" }),
        (ChatMacroKind.GoodLuck, new[] { "boa sorte", "bom fim de semana" }),
        (ChatMacroKind.GoodRace, new[] { "boa corrida" }),
        (ChatMacroKind.Ok, new[] { "manda ok", "avisa ok", "fala ok", "no chat ok", "manda beleza" }),
    };

    public static bool TryParse(string? text, out CarRequest request)
    {
        request = new CarRequest();
        var t = IntentParser.Normalize(text);
        if (t.Length == 0) return false;

        // 1) Chat (frases sociais): antes de qualquer regra de box.
        foreach (var (kind, phrases) in ChatRules)
        {
            if (phrases.Any(p => t.Contains(p, StringComparison.Ordinal)))
            {
                request = new CarRequest
                {
                    Kind = CarRequestKind.ChatMacro,
                    Chat = kind,
                    Description = DescribeChat(kind),
                };
                return true;
            }
        }

        // 1b) Comandos do SDK fora do box (nao mexem em combustivel/pneus): gravacao de telemetria e texturas
        if (ContainsAny(t, "para de gravar a telemetria", "para de gravar telemetria", "para a gravacao da telemetria",
                "para a gravacao", "para de gravar", "encerra a gravacao da telemetria", "encerra a gravacao", "para a telemetria"))
        {
            request = new CarRequest { Kind = CarRequestKind.TelemetryStop, Description = "gravação de telemetria encerrada" };
            return true;
        }

        if (ContainsAny(t, "comeca a gravar a telemetria", "comeca a gravar telemetria", "comeca a gravar",
                "inicia a gravacao da telemetria", "inicia a gravacao", "inicia gravacao", "grava a telemetria", "grava telemetria"))
        {
            request = new CarRequest { Kind = CarRequestKind.TelemetryStart, Description = "gravação de telemetria iniciada" };
            return true;
        }

        if (ContainsAny(t, "recarrega as texturas", "recarrega texturas", "recarrega as pinturas", "recarrega a pintura",
                "recarrega a livery", "atualiza as texturas", "atualiza as pinturas"))
        {
            request = new CarRequest { Kind = CarRequestKind.ReloadTextures, Description = "texturas recarregadas" };
            return true;
        }

        // 2) Limpar tudo
        if (ContainsAny(t, "limpa tudo", "limpa todos", "limpa o box", "limpa os servicos", "limpa servicos",
                "desmarca tudo", "desmarca todos", "apaga tudo", "cancela tudo", "limpa o pit"))
        {
            request = new CarRequest { Kind = CarRequestKind.ClearAll, Description = "tudo limpo no box" };
            return true;
        }

        // 3) Combustivel: ate o fim / tanque cheio / cancelar
        if (ContainsAny(t, "abastece ate o fim", "abastecer ate o fim", "combustivel ate o fim", "poe o necessario",
                "coloca o necessario", "abastece para terminar", "poe para terminar", "coloca para terminar",
                "abastece pro fim", "poe pro fim", "abastece ate o final", "coloca ate o fim"))
        {
            request = new CarRequest { Kind = CarRequestKind.FuelToFinish, Description = "abastecimento até o fim" };
            return true;
        }

        if (ContainsAny(t, "tanque cheio", "enche o tanque", "encher o tanque", "enche tudo", "tanque completo"))
        {
            request = new CarRequest { Kind = CarRequestKind.FillTank, Description = "tanque cheio" };
            return true;
        }

        if (ContainsAny(t, "tira o combustivel", "cancela o abastecimento", "remove o abastecimento", "tira o abastecimento",
                "sem combustivel", "limpa o combustivel", "cancela o fuel", "tira o fuel", "desmarca o combustivel",
                "nao abastece", "nao quero combustivel"))
        {
            request = new CarRequest { Kind = CarRequestKind.ClearFuel, Description = "abastecimento desmarcado" };
            return true;
        }

        // 4) Combustivel com quantidade
        var liters = 0;
        var m = FuelWithVerb.Match(t);
        if (m.Success)
        {
            int.TryParse(m.Groups[2].Value, out liters);
        }
        else
        {
            m = FuelWithTarget.Match(t);
            if (m.Success) int.TryParse(m.Groups[1].Value, out liters);
        }

        if (liters > 0)
        {
            request = new CarRequest
            {
                Kind = CarRequestKind.FuelExact,
                Liters = liters,
                Description = $"{liters} litros no box",
            };
            return true;
        }

        // 5) Composto de pneu (antes da troca, que tambem fala "pneu")
        if (ContainsAny(t, "pneu de chuva", "pneus de chuva", "composto de chuva", "composto chuva", "pneu chuva", "composto wet", "para chuva"))
        {
            request = new CarRequest { Kind = CarRequestKind.TireCompound, CompoundIndex = 1, Description = "composto de chuva" };
            return true;
        }

        if (ContainsAny(t, "pneu seco", "pneus secos", "composto seco", "composto slick", "pneu slick", "coloca slick", "slick"))
        {
            request = new CarRequest { Kind = CarRequestKind.TireCompound, CompoundIndex = 0, Description = "composto seco" };
            return true;
        }

        // 6) Pneus: cancelar
        if (ContainsAny(t, "nao troca os pneus", "nao troca pneu", "nao trocar os pneus", "nao trocar pneu", "nao quero pneu",
                "tira os pneus", "tira a troca de pneu", "cancela os pneus", "cancela a troca de pneu", "sem pneus",
                "sem troca de pneu", "tira os pneus todos"))
        {
            request = new CarRequest { Kind = CarRequestKind.ClearTires, Description = "troca de pneus desmarcada" };
            return true;
        }

        // 7) Pneus: trocar (precisa de contexto de pneu/troca)
        if (t.Contains("pneu", StringComparison.Ordinal) || (ContainsAny(t, "troca", "trocar", "muda", "mudar") && ContainsAny(t, "dianteir", "traseir", "os 4", "os quatro", "todos")))
        {
            var tires = ParseTires(t);
            if (tires != TireSet.None)
            {
                request = new CarRequest
                {
                    Kind = CarRequestKind.Tires,
                    Tires = tires,
                    Description = DescribeTires(tires),
                };
                return true;
            }
        }

        // 8) Reparo rapido
        if (ContainsAny(t, "reparo rapido", "fast repair", "reparo", "repara o carro"))
        {
            if (ContainsAny(t, "desativa", "tira", "cancela", "desmarca", "sem ", "nao "))
            {
                request = new CarRequest { Kind = CarRequestKind.FastRepairOff, Description = "reparo rápido desmarcado" };
            }
            else
            {
                request = new CarRequest { Kind = CarRequestKind.FastRepairOn, Description = "reparo rápido marcado" };
            }

            return true;
        }

        // 9) Para-brisa
        if (ContainsAny(t, "para brisa", "parabrisa", "tear off", "tearoff", "limpa o vidro", "limpar o vidro", "limpa o para"))
        {
            if (ContainsAny(t, "tira", "cancela", "desmarca", "desativa", "sem "))
            {
                request = new CarRequest { Kind = CarRequestKind.WindshieldOff, Description = "limpeza de para-brisa desmarcada" };
            }
            else
            {
                request = new CarRequest { Kind = CarRequestKind.WindshieldOn, Description = "limpeza de para-brisa marcada" };
            }

            return true;
        }

        return false;
    }

    private static TireSet ParseTires(string t)
    {
        if (ContainsAny(t, "dianteiro esquerdo", "dianteira esquerda", "roda dianteira esquerda")) return TireSet.LeftFront;
        if (ContainsAny(t, "dianteiro direito", "dianteira direita", "roda dianteira direita")) return TireSet.RightFront;
        if (ContainsAny(t, "traseiro esquerdo", "traseira esquerda", "roda traseira esquerda")) return TireSet.LeftRear;
        if (ContainsAny(t, "traseiro direito", "traseira direita", "roda traseira direita")) return TireSet.RightRear;
        if (ContainsAny(t, "os 4", "os quatro", "quatro pneus", "4 pneus", "todos os pneus", "todos os quatro", "pneus todos")) return TireSet.All;
        if (ContainsAny(t, "dianteir", "frente")) return TireSet.Front;
        if (ContainsAny(t, "traseir", "atras")) return TireSet.Rear;
        if (ContainsAny(t, "esquerd")) return TireSet.Left;
        if (ContainsAny(t, "direit")) return TireSet.Right;
        return t.Contains("pneu", StringComparison.Ordinal) ? TireSet.All : TireSet.None;
    }

    public static string DescribeTires(TireSet set)
    {
        var names = new List<string>();
        if ((set & TireSet.LeftFront) != 0) names.Add("LF");
        if ((set & TireSet.RightFront) != 0) names.Add("RF");
        if ((set & TireSet.LeftRear) != 0) names.Add("LR");
        if ((set & TireSet.RightRear) != 0) names.Add("RR");
        return set == TireSet.All ? "troca dos 4 pneus" : "troca de pneu " + string.Join(" ", names);
    }

    public static string DescribeChat(ChatMacroKind kind) => kind switch
    {
        ChatMacroKind.PittingIn => "aviso de entrada no pit",
        ChatMacroKind.PittingOut => "aviso de saída do pit",
        ChatMacroKind.PassLeft => "passa pela esquerda",
        ChatMacroKind.PassRight => "passa pela direita",
        ChatMacroKind.Sorry => "desculpa",
        ChatMacroKind.Thanks => "obrigado",
        ChatMacroKind.YoureWelcome => "de nada",
        ChatMacroKind.Ok => "ok",
        ChatMacroKind.GoodLuck => "boa sorte",
        ChatMacroKind.GoodRace => "boa corrida",
        _ => "",
    };

    private static bool ContainsAny(string text, params string[] needles) =>
        needles.Any(n => text.Contains(n, StringComparison.Ordinal));
}
