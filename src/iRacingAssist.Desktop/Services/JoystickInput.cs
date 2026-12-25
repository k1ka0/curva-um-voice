using System.Runtime.InteropServices;

namespace iRacingAssist.Desktop.Services;

public sealed record JoystickInfo(int Index, string Name, int Buttons);

/// <summary>Joysticks/volantes pelo winmm (joyGetPosEx / joyGetDevCapsW): ate 32 botoes, polling a 60 Hz.</summary>
public static class JoystickInput
{
    private const uint JoyReturnButtons = 0x80;

    [StructLayout(LayoutKind.Sequential)]
    private struct JoyInfoEx
    {
        public uint Size;
        public uint Flags;
        public uint Xpos, Ypos, Zpos, Rpos, Upos, Vpos;
        public uint Buttons;
        public uint ButtonNumber;
        public uint Pov;
        public uint Reserved1, Reserved2;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct JoyCaps
    {
        public ushort Mid, Pid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Pname;
        public uint Xmin, Xmax, Ymin, Ymax, Zmin, Zmax;
        public uint NumButtons, PeriodMin, PeriodMax;
        public uint Rmin, Rmax, Umin, Umax, Vmin, Vmax;
        public uint Caps, MaxAxes, NumAxes, MaxButtons;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string RegKey;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string OemVxd;
    }

    [DllImport("winmm.dll")]
    private static extern uint joyGetNumDevs();

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern uint joyGetDevCapsW(nuint joyId, ref JoyCaps caps, uint size);

    [DllImport("winmm.dll")]
    private static extern uint joyGetPosEx(uint joyId, ref JoyInfoEx info);

    public static IReadOnlyList<JoystickInfo> List()
    {
        var result = new List<JoystickInfo>();
        try
        {
            var count = (int)Math.Min(16, joyGetNumDevs());
            for (var i = 0; i < count; i++)
            {
                var caps = new JoyCaps();
                var size = (uint)Marshal.SizeOf<JoyCaps>();
                if (joyGetDevCapsW((nuint)i, ref caps, size) != 0) continue;   // MMSYSERR_NOERROR = 0
                var name = OemName(caps.RegKey) ?? (caps.Pname ?? "").Trim();
                if (name.Length == 0) name = $"Joystick {i}";
                result.Add(new JoystickInfo(i, name, (int)caps.NumButtons));
            }
        }
        catch (Exception)
        {
            // sem joystick: lista vazia
        }

        return result;
    }

    /// <summary>Mascara de botoes pressionados (bit 0 = botao 1). Zero quando o aparelho nao responde.</summary>
    public static uint ReadButtons(int index)
    {
        try
        {
            var info = new JoyInfoEx
            {
                Size = (uint)Marshal.SizeOf<JoyInfoEx>(),
                Flags = JoyReturnButtons,
            };
            if (joyGetPosEx((uint)index, ref info) != 0) return 0;
            return info.Buttons;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static string? OemName(string? regKey)
    {
        if (string.IsNullOrWhiteSpace(regKey)) return null;
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\{regKey}");
            return key?.GetValue("OEMName") as string;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
