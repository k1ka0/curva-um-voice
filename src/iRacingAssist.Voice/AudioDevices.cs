using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace iRacingAssist.Voice;

public sealed record AudioDevice(int Number, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// Lista e resolve dispositivos de audio do Windows pelo NAudio (indice WinMM + nome).
/// Os nomes vem do WASAPI (completos); o WinMM (usado para gravar/tocar) trunca em 31 caracteres,
/// entao cada dispositivo WinMM e casado com o endpoint WASAPI pelo prefixo do nome.
/// </summary>
public static class AudioDevices
{
    public const int SystemDefault = -1;
    public const string DefaultLabel = "Padrão do Windows";

    public static IReadOnlyList<AudioDevice> Capture()
    {
        var list = new List<AudioDevice> { new(SystemDefault, DefaultLabel) };
        try
        {
            var winmm = new List<string>();
            for (var i = 0; i < WaveIn.DeviceCount; i++) winmm.Add(WaveIn.GetCapabilities(i).ProductName?.Trim() ?? "");
            var full = FullNames(DataFlow.Capture);
            var used = new HashSet<int>();
            for (var i = 0; i < winmm.Count; i++)
            {
                list.Add(new AudioDevice(i, MatchFullName(winmm[i], full, used) ?? (winmm[i].Length > 0 ? winmm[i] : $"Microfone {i}")));
            }
        }
        catch (Exception)
        {
            // sem dispositivos de captura: fica so o padrao
        }

        return list;
    }

    public static IReadOnlyList<AudioDevice> Playback()
    {
        var list = new List<AudioDevice> { new(SystemDefault, DefaultLabel) };
        try
        {
            var winmm = new List<string>();
            for (var i = 0; i < WaveOut.DeviceCount; i++) winmm.Add(WaveOut.GetCapabilities(i).ProductName?.Trim() ?? "");
            var full = FullNames(DataFlow.Render);
            var used = new HashSet<int>();
            for (var i = 0; i < winmm.Count; i++)
            {
                list.Add(new AudioDevice(i, MatchFullName(winmm[i], full, used) ?? (winmm[i].Length > 0 ? winmm[i] : $"Saída {i}")));
            }
        }
        catch (Exception)
        {
            // sem dispositivos de saida: fica so o padrao
        }

        return list;
    }

    /// <summary>Nome salvo na configuracao -> indice do NAudio. Vazio/desconhecido = padrao do Windows (-1).</summary>
    public static int ResolveNumber(IReadOnlyList<AudioDevice> devices, string? nameOrEmpty)
    {
        if (string.IsNullOrWhiteSpace(nameOrEmpty)) return SystemDefault;
        var wanted = nameOrEmpty.Trim();

        foreach (var device in devices)
        {
            if (device.Number != SystemDefault && string.Equals(device.Name, wanted, StringComparison.OrdinalIgnoreCase))
            {
                return device.Number;
            }
        }

        // nome salvo antes vinha truncado em 31 caracteres: aceita prefixo nos dois sentidos
        foreach (var device in devices)
        {
            if (device.Number == SystemDefault || device.Name.Length == 0) continue;
            if (device.Name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase) || wanted.StartsWith(device.Name, StringComparison.OrdinalIgnoreCase))
            {
                return device.Number;
            }
        }

        return SystemDefault;
    }

    public static string NameOf(IReadOnlyList<AudioDevice> devices, int number)
    {
        foreach (var device in devices)
        {
            if (device.Number == number) return device.Name;
        }

        return DefaultLabel;
    }

    private static List<string> FullNames(DataFlow flow)
    {
        var result = new List<string>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
            {
                result.Add(device.FriendlyName?.Trim() ?? "");
            }
        }
        catch (Exception)
        {
        }

        return result;
    }

    private static string? MatchFullName(string winmmName, List<string> fullNames, HashSet<int> used)
    {
        var key = winmmName.Trim();
        if (key.Length == 0) return null;
        for (var i = 0; i < fullNames.Count; i++)
        {
            if (used.Contains(i) || fullNames[i].Length == 0) continue;
            if (fullNames[i].StartsWith(key, StringComparison.OrdinalIgnoreCase) || key.StartsWith(fullNames[i], StringComparison.OrdinalIgnoreCase))
            {
                used.Add(i);
                return fullNames[i];
            }
        }

        return null;
    }
}
