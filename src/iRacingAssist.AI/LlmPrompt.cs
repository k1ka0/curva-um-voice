using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace iRacingAssist.AI;

/// <summary>
/// Prompt e contrato JSON da IA local. O modelo so pode propor intencoes conhecidas ou
/// frases do vocabulario de comandos; quem valida e executa e o caminho deterministico.
/// </summary>
public static class LlmPrompt
{
    private static readonly (string Intent, string Description)[] Intents =
    {
        ("GetFuelLevel", "quanto combustível tem"),
        ("GetConsumption", "consumo médio por volta ('quanto estou gastando')"),
        ("GetAutonomy", "quantas voltas o combustível ainda dá"),
        ("CanFinishRace", "se dá para terminar a corrida com o combustível"),
        ("GetFuelToEnd", "quanto combustível falta/precisa para terminar"),
        ("FuelSaving", "quanto precisa economizar por volta"),
        ("WhereLosingTime", "onde está perdendo tempo / ponto fraco"),
        ("IdealLap", "volta ideal (soma dos melhores setores)"),
        ("GetLapTimes", "última volta e melhor volta da sessão"),
        ("GetBestLapHistory", "melhor volta guardada neste circuito"),
        ("GetFuelHistory", "consumo médio guardado com este carro/pista"),
        ("GetSessionInfo", "sessão, circuito, carro, volta atual"),
        ("GetPosition", "posição na corrida"),
        ("GetBoxStatus", "o que está marcado no box"),
        ("GetRacePlan", "plano de corrida: paradas, janela da próxima parada, quanto colocar"),
        ("GetSide", "tem carro do meu lado (esquerda/direita)"),
        ("GetCarAhead", "carro da frente: quem, distância, gap"),
        ("GetCarBehind", "carro de trás: quem, distância, gap"),
        ("GetLeader", "quem é o líder / líder da classe / gap para o líder"),
        ("GetIncidents", "quantos incidentes eu tenho / quanto falta para o limite"),
        ("GetRepair", "tempo de reparo no box / guincho"),
        ("AskCorner", "o que eu faço na curva N / como estou na curva N (o número vai na frase)"),
        ("AskGoal", "minha meta na sessão / quanto falta para a meta"),
        ("GetSessionReport", "relatório/resumo da corrida até agora"),
        ("Help", "o que o assistente sabe fazer"),
        ("VehicleControlUnsupported", "faróis, limpador, pisca (não suportado)"),
    };

    public static readonly string[] AllowedIntents = Intents.Select(i => i.Intent).Concat(new[] { "CarCommand", "ChatCommand" }).ToArray();

    public static string System { get; } = BuildSystem();

    private static string BuildSystem()
    {
        var builder = new StringBuilder();
        builder.AppendLine("Você é o engenheiro de corrida do piloto dentro do aplicativo iRacing Assist AI.");
        builder.AppendLine("Sua única tarefa é converter a fala do piloto em ações que o aplicativo já sabe executar.");
        builder.AppendLine();
        builder.AppendLine("Responda SOMENTE com JSON, sem nada antes ou depois, neste formato:");
        builder.AppendLine("{\"actions\":[{\"intent\":\"<INTENCAO>\",\"phrase\":\"<frase>\"}],\"reply\":\"\",\"answer\":\"\"}");
        builder.AppendLine();
        builder.AppendLine("Regras:");
        builder.AppendLine("- No máximo 3 ações.");
        builder.AppendLine("- Para perguntas use exatamente um destes nomes em \"intent\" (e deixe \"phrase\" vazio):");
        foreach (var (intent, description) in Intents)
        {
            builder.AppendLine($"  - {intent}: {description}");
        }

        builder.AppendLine("- Para comandos de box use \"intent\":\"CarCommand\" e em \"phrase\" uma frase curta do nosso vocabulário, por exemplo:");
        builder.AppendLine("  \"coloca 30 litros no box\", \"abastece até o fim\", \"tanque cheio\", \"tira o abastecimento\", \"troca os pneus\",");
        builder.AppendLine("  \"troca os pneus dianteiros\", \"troca o pneu traseiro esquerdo\", \"não troca os pneus\", \"pneu de chuva\",");
        builder.AppendLine("  \"pneu seco\", \"ativa o reparo rápido\", \"limpa o para-brisa\", \"limpa tudo\", \"avisa que vou entrar no pit\", \"vou sair do box\".");
        builder.AppendLine("- Para mensagens de chat use \"intent\":\"ChatCommand\" e em \"phrase\" a frase do chat (ex.: \"avisa que vou entrar no pit\").");
        builder.AppendLine("- Se o piloto disser duas coisas na mesma frase, devolva duas ações.");
        builder.AppendLine("- \"reply\" é só para conversa (bom dia, obrigado, desculpa, tudo bem). NUNCA escreva números em \"reply\": os números vêm só do aplicativo.");
        builder.AppendLine("- \"answer\": use SOMENTE para perguntas sobre os dados do piloto que nenhuma intenção acima cobre (ex.: \"quanto falta para o fim?\", \"qual meu melhor setor?\", \"quantas voltas eu já fiz?\", \"como está a pista?\", \"qual a temperatura?\"). Regras do answer:");
        builder.AppendLine("  - No máximo 2 frases, português, sem listas e sem markdown.");
        builder.AppendLine("  - Use SOMENTE números que aparecem no Contexto, exatamente como aparecem lá; NUNCA calcule, some, arredonde nem invente.");
        builder.AppendLine("  - Se a resposta precisar de um número que não está no Contexto, deixe \"answer\" vazio.");
        builder.AppendLine("  - Se houver ação em \"actions\", deixe \"answer\" vazio.");
        builder.AppendLine("- Se não der para mapear nada, responda {\"actions\":[],\"reply\":\"\"}.");
        builder.AppendLine("- Português do Brasil, sempre.");
        return builder.ToString();
    }

    public static string BuildUser(string text, string telemetrySummary)
    {
        var builder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(telemetrySummary))
        {
            builder.AppendLine("Contexto (resumo do aplicativo; os ÚNICOS números que você pode usar):");
            builder.AppendLine(telemetrySummary);
        }

        builder.Append("Fala do piloto: ").Append(text?.Trim() ?? "");
        return builder.ToString();
    }

    /// <summary>Le o JSON do modelo (aceita bloco ```json ... ```), filtra intencoes desconhecidas.</summary>
    public static LlmSuggestion? Parse(string? content, int maxActions = 3)
    {
        if (string.IsNullOrWhiteSpace(content)) return null;

        var json = ExtractJson(content);
        if (json is null) return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            var actions = new List<LlmAction>();
            if (root.TryGetProperty("actions", out var actionsElement) && actionsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var element in actionsElement.EnumerateArray())
                {
                    if (actions.Count >= maxActions) break;
                    if (element.ValueKind != JsonValueKind.Object) continue;
                    var intentRaw = ReadString(element, "intent");
                    var phrase = ReadString(element, "phrase");
                    if (intentRaw.Length == 0) continue;

                    var intent = CanonicalIntent(intentRaw);
                    if (intent is null) continue;

                    if (intent is "CarCommand" or "ChatCommand")
                    {
                        if (phrase.Length == 0) continue;
                        actions.Add(new LlmAction(intent, phrase));
                    }
                    else
                    {
                        actions.Add(new LlmAction(intent, ""));
                    }
                }
            }

            var reply = SanitizeReply(ReadString(root, "reply"), actions.Count > 0);
            var answer = SanitizeAnswer(ReadString(root, "answer"), actions.Count > 0);
            if (actions.Count == 0 && reply.Length == 0 && answer.Length == 0) return null;
            return new LlmSuggestion(actions, reply, json, answer);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string ExtractJson(string content)
    {
        var text = content.Trim();
        var fence = Regex.Match(text, @"```(?:json)?\s*(\{.*\})\s*```", RegexOptions.Singleline);
        if (fence.Success) return fence.Groups[1].Value;

        var first = text.IndexOf('{');
        var last = text.LastIndexOf('}');
        if (first < 0 || last <= first) return "";
        return text[first..(last + 1)];
    }

    private static string ReadString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return "";
        return value.ValueKind switch
        {
            JsonValueKind.String => (value.GetString() ?? "").Trim(),
            _ => "",
        };
    }

    private static string? CanonicalIntent(string raw)
    {
        foreach (var allowed in AllowedIntents)
        {
            if (string.Equals(allowed, raw, StringComparison.OrdinalIgnoreCase)) return allowed;
        }

        return null;
    }

    /// <summary>Resposta a pergunta livre sobre os dados: curta, sem markdown; numeros validados depois contra o resumo (FactSheet).</summary>
    private static string SanitizeAnswer(string answer, bool hasActions)
    {
        if (hasActions || string.IsNullOrWhiteSpace(answer)) return "";
        var text = Regex.Replace(answer.Replace("\r", " ").Replace("\n", " "), @"\s+", " ").Trim();
        if (text.Contains("**") || text.Contains("##") || text.Contains("```") || text.StartsWith("- ", StringComparison.Ordinal)) return "";
        if (text.Length > 300) text = text[..300].TrimEnd();
        return text;
    }

    /// <summary>Conversa pura: sem numeros (nao pode inventar telemetria), curta e numa linha.</summary>
    private static string SanitizeReply(string reply, bool hasActions)
    {
        if (string.IsNullOrWhiteSpace(reply)) return "";
        var text = Regex.Replace(reply.Replace("\r", " ").Replace("\n", " "), @"\s+", " ").Trim();
        if (text.Any(char.IsDigit)) return "";
        if (text.Length > 240) text = text[..240].TrimEnd();
        if (hasActions && text.Length > 0) return "";   // com acoes, a resposta vem do aplicativo
        return text;
    }
}
