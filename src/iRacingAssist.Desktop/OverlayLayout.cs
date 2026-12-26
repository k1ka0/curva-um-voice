using System.Runtime.InteropServices;

namespace iRacingAssist.Desktop;

/// <summary>
/// Posicionamento da legenda flutuante (overlay): presets de canto, posicao personalizada
/// (arrastada com o mouse) e a lista de monitores do Windows (Win32 EnumDisplayMonitors).
/// O calculo (Place) e puro e usa DIPs; o overlay converte a area de trabalho fisica do
/// monitor escolhido para DIPs pela escala da tela principal.
/// </summary>
public static class OverlayLayout
{
    public sealed record Preset(string Id, string Label);

    public const string Default = "BottomCenter";
    public const string Custom = "Custom";

    public static IReadOnlyList<Preset> Presets { get; } = new Preset[]
    {
        new("BottomCenter", "Inferior centro"),
        new("BottomLeft", "Inferior esquerda"),
        new("BottomRight", "Inferior direita"),
        new("TopCenter", "Superior centro"),
        new("TopLeft", "Superior esquerda"),
        new("TopRight", "Superior direita"),
        new("MiddleLeft", "Meio esquerda"),
        new("MiddleRight", "Meio direita"),
        new(Custom, "Personalizada (arrastada)"),
    };

    public static string Normalize(string? id)
    {
        foreach (var p in Presets)
        {
            if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) return p.Id;
        }

        return Default;
    }

    public static string LabelOf(string? id) => Presets[IndexOf(id)].Label;

    public static int IndexOf(string? id)
    {
        var normalized = Normalize(id);
        for (var i = 0; i < Presets.Count; i++)
        {
            if (Presets[i].Id == normalized) return i;
        }

        return 0;
    }

    /// <summary>Canto superior esquerdo da legenda (em DIPs) dentro da area informada; nunca sai da area.</summary>
    public static (double Left, double Top) Place(string? preset, double areaLeft, double areaTop, double areaWidth, double areaHeight,
        double width, double height, double customX = 0, double customY = 0)
    {
        const double margin = 32;
        const double topMargin = 48;
        const double bottomMargin = 96;
        var id = Normalize(preset);

        var centerX = areaLeft + (areaWidth - width) / 2;
        var rightX = areaLeft + areaWidth - width - margin;
        var middleY = areaTop + (areaHeight - height) / 2;
        var bottomY = areaTop + areaHeight - height - bottomMargin;

        var (left, top) = id switch
        {
            "BottomLeft" => (areaLeft + margin, bottomY),
            "BottomRight" => (rightX, bottomY),
            "TopCenter" => (centerX, areaTop + topMargin),
            "TopLeft" => (areaLeft + margin, areaTop + topMargin),
            "TopRight" => (rightX, areaTop + topMargin),
            "MiddleLeft" => (areaLeft + margin, middleY),
            "MiddleRight" => (rightX, middleY),
            Custom => (customX, customY),
            _ => (centerX, bottomY),
        };

        left = width >= areaWidth ? areaLeft : Math.Clamp(left, areaLeft, areaLeft + areaWidth - width);
        top = height >= areaHeight ? areaTop : Math.Clamp(top, areaTop, areaTop + areaHeight - height);
        return (left, top);
    }
}

/// <summary>Monitor do Windows em pixels fisicos (area total e area de trabalho, sem a barra de tarefas).</summary>
public sealed record MonitorRect(string Device, int X, int Y, int Width, int Height, bool IsPrimary, int WorkX, int WorkY, int WorkWidth, int WorkHeight)
{
    public string Label => $"{Width}×{Height}" + (IsPrimary ? " (principal)" : "");
}

/// <summary>Lista os monitores na ordem do Windows com o principal primeiro (ordem estavel para salvar o indice).</summary>
public static class Monitors
{
    private const uint MonitorInfoPrimary = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

    public static IReadOnlyList<MonitorRect> All()
    {
        var list = new List<MonitorRect>();
        try
        {
            MonitorEnumProc callback = (IntPtr hMonitor, IntPtr hdc, ref RECT rect, IntPtr data) =>
            {
                var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
                if (GetMonitorInfo(hMonitor, ref info))
                {
                    list.Add(new MonitorRect(
                        info.szDevice ?? "",
                        info.rcMonitor.Left, info.rcMonitor.Top,
                        info.rcMonitor.Right - info.rcMonitor.Left, info.rcMonitor.Bottom - info.rcMonitor.Top,
                        (info.dwFlags & MonitorInfoPrimary) != 0,
                        info.rcWork.Left, info.rcWork.Top,
                        info.rcWork.Right - info.rcWork.Left, info.rcWork.Bottom - info.rcWork.Top));
                }

                return true;
            };
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
        }
        catch (Exception)
        {
            // sem monitores enumeraveis: o overlay cai no calculo com a tela principal (SystemParameters)
        }

        return list.OrderByDescending(m => m.IsPrimary).ThenBy(m => m.X).ThenBy(m => m.Y).ToList();
    }
}
