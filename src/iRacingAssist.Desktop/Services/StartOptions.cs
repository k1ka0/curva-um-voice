namespace iRacingAssist.Desktop.Services;

/// <summary>Opcoes de linha de comando. --demo forca a fonte simulada; --timescale=N acelera a demo.</summary>
public sealed class StartOptions
{
    public bool Demo { get; init; }

    /// <summary>Multiplicador de tempo do modo demo (1 = tempo real; 10 = uma volta de 93 s em 9,3 s).</summary>
    public double TimeScale { get; init; } = 1.0;

    /// <summary>Modo linha de comando: importa este arquivo .ibt, grava o relatorio e sai.</summary>
    public string? ImportIbtPath { get; init; }

    /// <summary>Modo linha de comando: gera o diagnóstico do ambiente e sai.</summary>
    public bool Diagnostico { get; init; }

    public static StartOptions Parse(string[] args)
    {
        var demo = args.Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));
        var scale = 1.0;
        foreach (var arg in args)
        {
            if (arg.StartsWith("--timescale=", StringComparison.OrdinalIgnoreCase)
                && double.TryParse(arg["--timescale=".Length..], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            {
                scale = Math.Clamp(parsed, 0.1, 60);
            }
        }

        string? importIbt = null;
        foreach (var arg in args)
        {
            if (arg.StartsWith("--import-ibt=", StringComparison.OrdinalIgnoreCase))
            {
                importIbt = arg["--import-ibt=".Length..].Trim('"');
            }
        }

        var diagnostico = args.Any(a => a.Equals("--diagnostico", StringComparison.OrdinalIgnoreCase));
        return new StartOptions { Demo = demo, TimeScale = scale, ImportIbtPath = importIbt, Diagnostico = diagnostico };
    }
}
