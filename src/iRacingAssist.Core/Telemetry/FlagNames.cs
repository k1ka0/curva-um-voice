namespace iRacingAssist.Core.Telemetry;

/// <summary>Bandeiras do iRacing (irsdk_Flags) resumidas para texto.</summary>
public static class FlagNames
{
    public const uint Checkered = 0x000001;
    public const uint White = 0x000002;
    public const uint Green = 0x000004;
    public const uint Yellow = 0x000008;
    public const uint Red = 0x000010;
    public const uint Blue = 0x000020;
    public const uint Debris = 0x000040;
    public const uint Crossed = 0x000080;
    public const uint YellowWaving = 0x000100;
    public const uint OneLapToGreen = 0x000200;
    public const uint GreenHeld = 0x000400;
    public const uint TenToGo = 0x000800;
    public const uint FiveToGo = 0x001000;
    public const uint Caution = 0x004000;
    public const uint CautionWaving = 0x008000;
    public const uint Black = 0x010000;
    public const uint Disqualify = 0x020000;
    public const uint Repair = 0x100000;

    public static string Describe(uint flags)
    {
        var parts = new List<string>();
        if ((flags & Checkered) != 0) parts.Add("Bandeira quadriculada");
        if ((flags & White) != 0) parts.Add("Bandeira branca");
        if ((flags & Green) != 0) parts.Add("Bandeira verde");
        if ((flags & Yellow) != 0) parts.Add("Bandeira amarela");
        if ((flags & Red) != 0) parts.Add("Bandeira vermelha");
        if ((flags & Blue) != 0) parts.Add("Bandeira azul");
        if ((flags & Debris) != 0) parts.Add("Detritos na pista");
        if ((flags & Crossed) != 0) parts.Add("Bandeira cruzada");
        if ((flags & OneLapToGreen) != 0) parts.Add("Uma volta para a verde");
        if ((flags & TenToGo) != 0) parts.Add("Dez voltas para o fim");
        if ((flags & FiveToGo) != 0) parts.Add("Cinco voltas para o fim");
        if ((flags & Caution) != 0) parts.Add("Full course yellow");
        if ((flags & Black) != 0) parts.Add("Bandeira preta");
        if ((flags & Disqualify) != 0) parts.Add("Desclassificado");
        if ((flags & Repair) != 0) parts.Add("Reparo obrigatorio");
        return parts.Count == 0 ? "Verde" : string.Join(", ", parts);
    }
}
