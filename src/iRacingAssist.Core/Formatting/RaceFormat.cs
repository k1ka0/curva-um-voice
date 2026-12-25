using System.Globalization;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Formatting;

/// <summary>Formatacao em pt-BR para numeros, litros e tempos de volta.</summary>
public static class RaceFormat
{
    public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Number(double value, string format = "0.0") =>
        value.ToString(format, PtBr);

    public static string Liters(double value, string format = "0.0") =>
        $"{value.ToString(format, PtBr)} litros";

    public static string Kmh(double value) => $"{Number(value, "0")} km/h";

    /// <summary>Segundos para 1:33.104. Valores nao positivos viram "sem tempo".</summary>
    public static string LapTime(double? seconds)
    {
        if (seconds is null || seconds.Value <= 0) return "sem tempo";
        var ts = TimeSpan.FromSeconds(seconds.Value);
        var totalMinutes = (int)ts.TotalMinutes;
        return $"{totalMinutes}:{ts.Seconds:00}.{ts.Milliseconds:000}";
    }

    public static string Ordinal(int position) => position switch
    {
        1 => "primeiro lugar",
        2 => "segundo lugar",
        3 => "terceiro lugar",
        4 => "quarto lugar",
        5 => "quinto lugar",
        6 => "sexto lugar",
        7 => "sétimo lugar",
        8 => "oitavo lugar",
        9 => "nono lugar",
        10 => "décimo lugar",
        _ => $"{position}º lugar",
    };

    public static string SessionKindText(SessionKind kind) => kind switch
    {
        SessionKind.Race => "Corrida",
        SessionKind.Practice => "Treino",
        SessionKind.Qualify => "Classificacao",
        SessionKind.Warmup => "Aquecimento",
        SessionKind.Test => "Teste",
        _ => "Sessao desconhecida",
    };
}