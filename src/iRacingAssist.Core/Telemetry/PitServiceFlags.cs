namespace iRacingAssist.Core.Telemetry;

/// <summary>Bits de irsdk_PitSvFlags (servicos marcados para o proximo pit stop).</summary>
public static class PitServiceFlags
{
    public const int LeftFront = 0x01;
    public const int RightFront = 0x02;
    public const int LeftRear = 0x04;
    public const int RightRear = 0x08;
    public const int Fuel = 0x10;
    public const int Windshield = 0x20;
    public const int FastRepair = 0x40;

    public const int TiresMask = 0x0F;
    public const int AllMask = 0x7F;

    /// <summary>Texto curto do que esta marcado no box. Ex.: "30 L · pneus LF RF · fast repair".</summary>
    public static string Describe(int? flags, double? fuelLiters)
    {
        var f = flags ?? 0;
        var parts = new List<string>();

        var tires = new List<string>();
        if ((f & LeftFront) != 0) tires.Add("LF");
        if ((f & RightFront) != 0) tires.Add("RF");
        if ((f & LeftRear) != 0) tires.Add("LR");
        if ((f & RightRear) != 0) tires.Add("RR");
        if (tires.Count > 0)
        {
            parts.Add(tires.Count == 4 ? "4 pneus" : "pneus " + string.Join(" ", tires));
        }

        if ((f & Fuel) != 0)
        {
            var liters = fuelLiters is > 0 ? fuelLiters.Value.ToString("0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + " L" : "combustível";
            parts.Add(liters);
        }

        if ((f & Windshield) != 0) parts.Add("para-brisa");
        if ((f & FastRepair) != 0) parts.Add("reparo rápido");

        return parts.Count == 0 ? "Nada marcado" : string.Join(" · ", parts);
    }
}
