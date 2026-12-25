using System.Diagnostics;
using System.Runtime.InteropServices;

namespace iRacingAssist.Telemetry;

/// <summary>
/// UIPI (Windows): se o iRacing roda como Administrador e este app nao, o broadcast e
/// descartado silenciosamente pelo Windows. Detecta isso para avisar o piloto.
/// </summary>
public static class ElevationGuard
{
    private const uint Th32CsSnapProcess = 0x00000002;
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 0x0008;
    private const int TokenElevation = 20;
    private const int ErrorAccessDenied = 5;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry32
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public IntPtr DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriClassBase;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry32 entry);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry32 entry);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returnLength);

    public static bool IsCurrentProcessElevated()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>true = iRacing elevado; false = nao elevado ou nao esta rodando; null = indeterminado.</summary>
    public static bool? IsSimElevated()
    {
        IntPtr snapshot = IntPtr.Zero;
        try
        {
            snapshot = CreateToolhelp32Snapshot(Th32CsSnapProcess, 0);
            if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1)) return null;

            var entry = new ProcessEntry32 { Size = (uint)Marshal.SizeOf<ProcessEntry32>() };
            if (!Process32FirstW(snapshot, ref entry)) return null;

            var pid = 0u;
            do
            {
                if (string.Equals(entry.ExeFile, "iracingsim64dx11.exe", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(entry.ExeFile, "iracingsim64.exe", StringComparison.OrdinalIgnoreCase))
                {
                    pid = entry.ProcessId;
                    break;
                }
            }
            while (Process32NextW(snapshot, ref entry));

            if (pid == 0) return false;

            var process = OpenProcess(ProcessQueryLimitedInformation, false, pid);
            if (process == IntPtr.Zero)
            {
                return Marshal.GetLastWin32Error() == ErrorAccessDenied ? true : null;
            }

            try
            {
                if (!OpenProcessToken(process, TokenQuery, out var token))
                {
                    return IsCurrentProcessElevated() ? null : true;
                }

                try
                {
                    if (GetTokenInformation(token, TokenElevation, out var elevated, sizeof(int), out _))
                    {
                        return elevated != 0;
                    }

                    return null;
                }
                finally
                {
                    CloseHandle(token);
                }
            }
            finally
            {
                CloseHandle(process);
            }
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (snapshot != IntPtr.Zero) CloseHandle(snapshot);
        }
    }
}
