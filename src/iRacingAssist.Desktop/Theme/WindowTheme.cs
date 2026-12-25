using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace iRacingAssist.Desktop.Theme;

/// <summary>Barra de titulo escura no Windows 11 (atributo 20 = modo escuro, 35 = cor da legenda).</summary>
public static class WindowTheme
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void ApplyDark(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;

        try
        {
            var dark = 1;
            DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
            var caption = 0x001A1611; // COLORREF BGR de #11161A
            DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));
        }
        catch (DllNotFoundException)
        {
        }
        catch (EntryPointNotFoundException)
        {
        }
    }
}
