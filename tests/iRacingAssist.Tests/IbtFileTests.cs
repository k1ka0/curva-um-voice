using System.Text;
using iRacingAssist.Core.Analysis;
using iRacingAssist.Telemetry;

namespace iRacingAssist.Tests;

/// <summary>Gera um .ibt sintetico com o formato da SDK e confere a importacao.</summary>
public class IbtFileTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"test-{Guid.NewGuid():N}.ibt");

    public void Dispose()
    {
        try { File.Delete(_file); } catch (IOException) { }
    }

    private sealed record VarDef(string Name, int Type, int Size);

    private static readonly VarDef[] Layout =
    {
        new("Speed", 4, 4), new("RPM", 4, 4), new("Gear", 4, 4), new("Throttle", 4, 4), new("Brake", 4, 4),
        new("FuelLevel", 4, 4), new("FuelUsePerHour", 4, 4), new("LapDistPct", 4, 4),
        new("LapCurrentLapTime", 4, 4), new("LapLastLapTime", 4, 4), new("LapBestLapTime", 4, 4),
        new("Lap", 2, 4), new("PlayerCarPosition", 2, 4), new("SessionLapsRemain", 2, 4), new("SessionFlags", 2, 4),
        new("IsOnTrack", 1, 1), new("OnPitRoad", 1, 1),
    };

    private const string Yaml = """
        WeekendInfo:
          TrackDisplayName: Autodromo de Teste
          TrackLength: 4.31 km
        SessionInfo:
          CurrentSessionNum: 0
          Sessions:
          - SessionNum: 0
            SessionType: Race
        DriverInfo:
          DriverCarIdx: 0
          DriverCarFuelMaxLtr: 46
          Drivers:
          - CarIdx: 0
            CarScreenName: Carro de Teste
        SplitTimeInfo:
          Sectors:
          - SectorNum: 0
            SectorStartPct: 0.0
          - SectorNum: 1
            SectorStartPct: 0.3333
          - SectorNum: 2
            SectorStartPct: 0.6667
        """;

    private void WriteIbt(double[] lapTimes)
    {
        var offsets = new Dictionary<string, int>();
        var cursor = 0;
        foreach (var v in Layout)
        {
            offsets[v.Name] = cursor;
            cursor += v.Size;
        }

        var bufLen = (cursor + 15) / 16 * 16;
        var yamlBytes = Encoding.UTF8.GetBytes(Yaml + "\0");
        var varHeaderOffset = 144;
        var sessionInfoOffset = varHeaderOffset + Layout.Length * 144;
        var dataOffset = (sessionInfoOffset + yamlBytes.Length + 15) / 16 * 16;

        var ticks = new List<byte[]>();
        double fuel = 30.0;
        var lapCount = lapTimes.Length;
        for (var lap = 1; lap <= lapCount + 1; lap++)
        {
            var lastLap = lap == 1 ? -1f : (float)lapTimes[lap - 2];
            var steps = lap <= lapCount ? 100 : 1;
            for (var i = 0; i < steps; i++)
            {
                var pct = lap <= lapCount ? i / 100.0 : 0.0;
                var row = new byte[bufLen];
                void F(string name, float value) => BitConverter.GetBytes(value).CopyTo(row, offsets[name]);
                void I(string name, int value) => BitConverter.GetBytes(value).CopyTo(row, offsets[name]);
                F("Speed", 45f);
                F("RPM", 5000f);
                F("Gear", 4f);
                F("Throttle", 0.5f);
                F("Brake", 0f);
                F("FuelLevel", (float)(fuel - pct * 2.4));
                F("FuelUsePerHour", 92f);
                F("LapDistPct", (float)pct);
                F("LapCurrentLapTime", (float)(pct * (lap <= lapCount ? lapTimes[lap - 1] : 0)));
                F("LapLastLapTime", lastLap);
                F("LapBestLapTime", lastLap);
                I("Lap", lap);
                I("PlayerCarPosition", 3);
                I("SessionLapsRemain", lapCount - lap + 1);
                I("SessionFlags", 0x4);
                row[offsets["IsOnTrack"]] = 1;
                row[offsets["OnPitRoad"]] = 0;
                ticks.Add(row);
            }

            fuel -= 2.4;
        }

        using var stream = File.Create(_file);
        var header = new byte[dataOffset];
        void H(int offset, int value) => BitConverter.GetBytes(value).CopyTo(header, offset);
        H(0, 2);                                  // ver
        H(4, 1);                                  // status
        H(8, 60);                                 // tickRate
        H(12, 1);                                 // sessionInfoUpdate
        H(16, yamlBytes.Length);                  // sessionInfoLen
        H(20, sessionInfoOffset);                 // sessionInfoOffset
        H(24, Layout.Length);                     // numVars
        H(28, varHeaderOffset);                   // varHeaderOffset
        H(32, 1);                                 // numBuf
        H(36, bufLen);                            // bufLen
        H(52, dataOffset);                        // var_buf[0].bufOffset
        H(136, lapCount);                         // diskSubHeader.sessionLapCount
        H(140, ticks.Count);                      // diskSubHeader.sessionRecordCount
        yamlBytes.CopyTo(header, sessionInfoOffset);

        for (var v = 0; v < Layout.Length; v++)
        {
            var at = varHeaderOffset + v * 144;
            H(at, Layout[v].Type);
            H(at + 4, offsets[Layout[v].Name]);
            H(at + 8, 1);
            Encoding.ASCII.GetBytes(Layout[v].Name).CopyTo(header, at + 16);
        }

        stream.Write(header);
        foreach (var tick in ticks) stream.Write(tick);
    }

    [Fact]
    public void LeCabecalhoESnapshots()
    {
        WriteIbt(new[] { 90.0 });

        using var file = IbtFile.Open(_file);

        Assert.Equal("Autodromo de Teste", file.TrackName);
        Assert.Equal("Carro de Teste", file.CarName);
        Assert.Equal(Core.Telemetry.SessionKind.Race, file.SessionKind);
        Assert.Equal(101, file.Records);
        var first = file.Snapshots().First();
        Assert.Equal(Core.Telemetry.SourceMode.Ibt, first.Mode);
        Assert.Equal(1, first.Lap);
        Assert.Equal(30.0, first.FuelLiters!.Value, 2);
        Assert.Equal(4.31, first.TrackLengthKm!.Value, 2);
        Assert.Equal(3, first.Position);
        Assert.Equal(3, file.SectorStartPcts!.Length);
    }

    [Fact]
    public void ImportaVoltasERelatorio()
    {
        WriteIbt(new[] { 90.0, 90.5 });

        var result = IbtImporter.Import(_file);

        Assert.Equal(2, result.Laps);
        Assert.Equal(2, result.ValidLaps);
        Assert.Equal(90.0, result.BestLapSec!.Value, 2);
        Assert.Equal(2.4, result.AverageFuelPerLap!.Value, 2);
        Assert.Equal(3, result.LapRecords[0].SectorTimesSec.Length);
        Assert.Equal(90.0, result.LapRecords[0].SectorTimesSec.Sum(), 2);
        Assert.Equal(101, result.LapRecords[0].Points.Length);
        Assert.Contains("Autodromo de Teste", result.Markdown);
        Assert.Contains("Melhor volta", result.Summary);
    }

    [Fact]
    public void ArquivoInexistente_ErroClaro()
    {
        var error = Assert.Throws<FileNotFoundException>(() => IbtFile.Open(_file + ".naoexiste"));
        Assert.Contains("ibt", error.Message);
    }

    [Fact]
    public void ArquivoLixo_NaoDerruba()
    {
        File.WriteAllBytes(_file, new byte[256]);

        Assert.Throws<InvalidDataException>(() => IbtFile.Open(_file));
    }
}
