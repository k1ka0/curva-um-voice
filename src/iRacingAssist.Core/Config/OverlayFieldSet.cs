namespace iRacingAssist.Core.Config;

/// <summary>
/// Campos que podem aparecer na legenda flutuante (overlay). Guardados no configuracoes.json
/// como lista separada por virgula em AppConfig.OverlayFields (ex.: "plan,answer,fuel,lap").
/// O padrao e o que a legenda mostrava antes da opcao existir (plano, ultima resposta, volta/posicao,
/// relativos, incidentes) mais o combustivel ao vivo.
/// </summary>
public static class OverlayFieldSet
{
    public sealed record Field(string Id, string Title, string Word);

    public static IReadOnlyList<Field> All { get; } = new[]
    {
        new Field("plan", "Plano", "plano"),
        new Field("answer", "Última resposta/alerta", "última resposta"),
        new Field("fuel", "Combustível", "combustível"),
        new Field("times", "Tempos (melhor/última volta)", "tempos"),
        new Field("lap", "Volta e posição", "volta e posição"),
        new Field("relatives", "Relativos (frente/atrás)", "relativos"),
        new Field("incidents", "Incidentes", "incidentes"),
    };

    public const string Default = "plan,answer,fuel,lap,relatives,incidents";
    public const string Compact = "plan,answer";
    public static string AllCsv => string.Join(",", All.Select(f => f.Id));

    public static string Normalize(string? csv)
    {
        if (csv is null) return Default;
        var tokens = csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return string.Join(",", All.Where(f => tokens.Contains(f.Id)).Select(f => f.Id));
    }

    public static HashSet<string> Parse(string? csv)
    {
        var normalized = Normalize(csv);
        return normalized.Length == 0
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : normalized.Split(',').ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static bool IsOn(string? csv, string id) => Parse(csv).Contains(id);

    public static string Set(string? csv, string id, bool on)
    {
        var current = Parse(csv);
        var field = All.FirstOrDefault(f => string.Equals(f.Id, id, StringComparison.OrdinalIgnoreCase));
        if (field is null) return Normalize(csv);
        if (on) current.Add(field.Id);
        else current.Remove(field.Id);
        return Normalize(string.Join(",", current));
    }

    public static string LabelOf(string? id)
    {
        var field = All.FirstOrDefault(f => string.Equals(f.Id, id, StringComparison.OrdinalIgnoreCase));
        return field?.Word ?? "";
    }
}
