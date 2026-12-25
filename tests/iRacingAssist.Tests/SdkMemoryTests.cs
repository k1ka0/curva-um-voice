using System.IO.MemoryMappedFiles;
using System.Text;
using iRacingAssist.Core.Telemetry;
using iRacingAssist.Telemetry;

namespace iRacingAssist.Tests;

/// <summary>
/// Monta uma memoria compartilhada sintetica com o layout do irsdk_header /
/// irsdk_varHeader e le com o IRacingSdkSource, sem o iRacing aberto.
/// </summary>
public class SdkMemoryTests
{
    private const int TotalSize = 64 * 1024;
    private const int VarHeaderOffset = 1024;
    private const int BufferOffset = 4096;
    private const int SessionInfoOffset = 8192;
    private const int BufLen = 64;
    private const int VarCount = 6;

    private const string SessionYamlText = """
WeekendInfo:
 TrackName: interlagos
 TrackLength: 4.31 km
 TrackDisplayName: Autódromo José Carlos Pace
DriverInfo:
 DriverCarIdx: 0
 Drivers:
 - CarIdx: 0
   CarScreenName: Ferrari 488 GT3 Evo 2020
SessionInfo:
 CurrentSessionNum: 0
 Sessions:
 - SessionNum: 0
   SessionLaps: 12
   SessionTime: unlimited
   SessionType: Race
""";

    private static byte[] BuildImage(bool extendedLayout)
    {
        var image = new byte[TotalSize];
        var session = Encoding.UTF8.GetBytes(SessionYamlText);
        Buffer.BlockCopy(session, 0, image, SessionInfoOffset, session.Length);

        WriteInt(image, 0, 2);                       // ver
        WriteInt(image, 4, 1);                       // status: irsdk_stConnected
        WriteInt(image, 8, 60);                      // tickRate
        WriteInt(image, 12, 7);                      // sessionInfoUpdate
        WriteInt(image, 16, session.Length);         // sessionInfoLen
        WriteInt(image, 20, SessionInfoOffset);      // sessionInfoOffset
        WriteInt(image, 24, VarCount);               // numVars
        WriteInt(image, 28, VarHeaderOffset);        // varHeaderOffset
        WriteInt(image, 32, 1);                      // numBuf
        WriteInt(image, 36, BufLen);                 // bufLen

        var varBufBase = extendedLayout ? 48 : 44;
        if (extendedLayout)
        {
            WriteInt(image, 40, 123);                // curBufTickCount
            image[44] = 0;                           // curBuf
        }
        else
        {
            image[40] = 0;                           // curBuf
        }

        WriteInt(image, varBufBase, 123);            // varBuf[0].tickCount
        WriteInt(image, varBufBase + 4, BufferOffset);

        var vars = new (string Name, int Type, int Offset)[]
        {
            ("Speed", 4, 0),
            ("FuelLevel", 4, 4),
            ("Lap", 2, 8),
            ("IsOnTrack", 1, 12),
            ("SessionLapsRemain", 2, 16),
            ("LapBestLapTime", 4, 20),
        };

        for (var i = 0; i < vars.Length; i++)
        {
            var o = VarHeaderOffset + i * 144;
            WriteInt(image, o, vars[i].Type);
            WriteInt(image, o + 4, vars[i].Offset);
            WriteInt(image, o + 8, 1);
            var name = Encoding.UTF8.GetBytes(vars[i].Name);
            Buffer.BlockCopy(name, 0, image, o + 16, name.Length);
        }

        WriteFloat(image, BufferOffset + 0, 50f);        // 50 m/s = 180 km/h
        WriteFloat(image, BufferOffset + 4, 18.5f);      // litros
        WriteInt(image, BufferOffset + 8, 4);            // volta
        image[BufferOffset + 12] = 1;                    // OnTrack
        WriteInt(image, BufferOffset + 16, 9);           // voltas restantes
        WriteFloat(image, BufferOffset + 20, 92.5f);     // melhor volta
        return image;
    }

    private static void WriteInt(byte[] buffer, int offset, int value) =>
        BitConverter.GetBytes(value).CopyTo(buffer, offset);

    private static void WriteFloat(byte[] buffer, int offset, float value) =>
        BitConverter.GetBytes(value).CopyTo(buffer, offset);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LeCabecalhoVariaveisESessionInfo_DoLayoutDaSdk(bool extendedLayout)
    {
        var name = @"Local\iRacingAssistTest-" + Guid.NewGuid().ToString("N");
        using var file = MemoryMappedFile.CreateNew(name, TotalSize);
        var image = BuildImage(extendedLayout);
        using (var accessor = file.CreateViewAccessor(0, TotalSize, MemoryMappedFileAccess.ReadWrite))
        {
            accessor.WriteArray(0, image, 0, image.Length);
        }

        using var source = new IRacingSdkSource(name);
        var snapshot = source.Read();

        Assert.Equal(SourceMode.IRacing, snapshot.Mode);
        Assert.Equal(extendedLayout ? 48 : 44, source.HeaderLayout);
        Assert.Equal(180, snapshot.SpeedKmh!.Value, 1);
        Assert.Equal(18.5, snapshot.FuelLiters!.Value, 2);
        Assert.Equal(4, snapshot.Lap);
        Assert.True(snapshot.OnTrack);
        Assert.Equal(9, snapshot.SessionLapsRemain);
        Assert.Equal(92.5, snapshot.LapBestSec!.Value, 2);
        Assert.Equal("Autódromo José Carlos Pace", snapshot.TrackName);
        Assert.Equal("Ferrari 488 GT3 Evo 2020", snapshot.CarName);
        Assert.Equal(SessionKind.Race, snapshot.SessionKind);
        Assert.Equal(12, snapshot.SessionLapsTotal);
        Assert.Equal(4.31, snapshot.TrackLengthKm!.Value, 2);
        // variaveis que nao existem na imagem ficam nulas, nunca zero inventado
        Assert.Null(snapshot.Rpm);
        Assert.Null(snapshot.Position);
    }

    [Fact]
    public void StatusDesconectado_RetornaDisconnected()
    {
        var name = @"Local\iRacingAssistTest-" + Guid.NewGuid().ToString("N");
        using var file = MemoryMappedFile.CreateNew(name, TotalSize);
        using var accessor = file.CreateViewAccessor(0, TotalSize, MemoryMappedFileAccess.ReadWrite);
        var image = BuildImage(true);
        WriteInt(image, 4, 0);   // status sem irsdk_stConnected
        accessor.WriteArray(0, image, 0, image.Length);

        using var source = new IRacingSdkSource(name);

        Assert.Equal(SourceMode.Disconnected, source.Read().Mode);
    }

    [Fact]
    public void NomeInexistente_RetornaDisconnectedSemExcecao()
    {
        using var source = new IRacingSdkSource(@"Local\iRacingAssistNaoExiste-" + Guid.NewGuid().ToString("N"));

        var snapshot = source.Read();

        Assert.Equal(SourceMode.Disconnected, snapshot.Mode);
        Assert.NotNull(source.LastError);
    }
}
