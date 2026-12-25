using iRacingAssist.Voice;

namespace iRacingAssist.Tests;

public class AudioDevicesTests
{
    [Fact]
    public void CapturaEColocacao_ComecamComPadraoDoWindows()
    {
        var capture = AudioDevices.Capture();
        var playback = AudioDevices.Playback();

        Assert.Equal(AudioDevices.SystemDefault, capture[0].Number);
        Assert.Equal(AudioDevices.DefaultLabel, capture[0].Name);
        Assert.Equal(AudioDevices.SystemDefault, playback[0].Number);
        Assert.Equal(AudioDevices.DefaultLabel, playback[0].Name);
    }

    [Fact]
    public void ListaDoMicrofone_TemOsDispositivosDaMaquina()
    {
        var capture = AudioDevices.Capture();

        if (capture.Count <= 1) return;   // maquina sem microfone: nada a medir
        Assert.Contains(capture, d => d.Number >= 0 && d.Name.Length > 0);
        Assert.All(capture.Skip(1), d => Assert.True(d.Number >= 0 && d.Name.Trim().Length > 0));
    }

    [Fact]
    public void ResolveNumero_PorNomeOuPadrao()
    {
        var devices = new[] { new AudioDevice(-1, "Padrão do Windows"), new AudioDevice(0, "Trust GXT 232 Microphone"), new AudioDevice(1, "Outro") };

        Assert.Equal(-1, AudioDevices.ResolveNumber(devices, ""));
        Assert.Equal(-1, AudioDevices.ResolveNumber(devices, null));
        Assert.Equal(-1, AudioDevices.ResolveNumber(devices, "Não existe"));
        Assert.Equal(0, AudioDevices.ResolveNumber(devices, "trust gxt 232 microphone"));
        Assert.Equal(1, AudioDevices.ResolveNumber(devices, "Outro"));
        Assert.Equal("Outro", AudioDevices.NameOf(devices, 1));
        Assert.Equal(AudioDevices.DefaultLabel, AudioDevices.NameOf(devices, 99));
    }

    [Fact]
    public void Sintetizador_AceitaDispositivoDeSaida()
    {
        using var synth = new WindowsSynthesizer();
        synth.OutputDeviceNumber = AudioDevices.SystemDefault;

        Assert.Equal(AudioDevices.SystemDefault, synth.OutputDeviceNumber);
    }
}
