using iRacingAssist.Core.Config;

namespace iRacingAssist.Tests;

public class AppConfigTests
{
    private static string TempFile() =>
        Path.Combine(Path.GetTempPath(), $"iracingassist-{Guid.NewGuid():N}.json");

    [Fact]
    public void SaveELoad_PreservamOsValores()
    {
        var path = TempFile();
        try
        {
            var config = new AppConfig { MarginLaps = 0.75, SpeechVolume = 55, SpeechRate = -1, VoiceName = "Microsoft Maria Desktop" };
            config.Save(path);

            var loaded = AppConfig.Load(path);

            Assert.Equal(0.75, loaded.MarginLaps);
            Assert.Equal(55, loaded.SpeechVolume);
            Assert.Equal(-1, loaded.SpeechRate);
            Assert.Equal("Microsoft Maria Desktop", loaded.VoiceName);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void JsonInvalido_VoltaAosPadroes()
    {
        var path = TempFile();
        try
        {
            File.WriteAllText(path, "{ isso não é json");
            var loaded = AppConfig.Load(path);
            Assert.Equal(0.5, loaded.MarginLaps);
            Assert.Equal(80, loaded.SpeechVolume);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ArquivoAusente_UsaPadroes()
    {
        var loaded = AppConfig.Load(TempFile());

        Assert.Equal(0.5, loaded.MarginLaps);
        Assert.Equal(0, loaded.SpeechRate);
    }
}
