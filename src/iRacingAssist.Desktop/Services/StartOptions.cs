namespace iRacingAssist.Desktop.Services;

/// <summary>Opcoes de linha de comando. --demo forca a fonte simulada.</summary>
public sealed class StartOptions
{
    public bool Demo { get; init; }

    public static StartOptions Parse(string[] args)
    {
        var demo = args.Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));
        return new StartOptions { Demo = demo };
    }
}
