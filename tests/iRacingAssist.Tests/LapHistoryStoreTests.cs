using iRacingAssist.Core.Analysis;
using iRacingAssist.History;

namespace iRacingAssist.Tests;

public class LapHistoryStoreTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"hist-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        try { File.Delete(_file); } catch (IOException) { }
    }

    private static LapRecord Lap(int number, double[] sectors, double fuel)
    {
        var points = new LapPoint[101];
        for (var pct = 0; pct <= 100; pct++) points[pct] = new LapPoint(pct, 150, 0.5, 0, 4, pct * 0.9);

        return new LapRecord
        {
            LapNumber = number,
            LapTimeSec = sectors.Sum(),
            Valid = true,
            FuelUsedLiters = fuel,
            Points = points,
            SectorTimesSec = sectors,
            SectorStarts = new[] { 0.0, 0.3333, 0.6667 },
        };
    }

    [Fact]
    public void GuardaVoltasESetores_EConsultaResumo()
    {
        using var store = new LapHistoryStore(_file);
        var session = store.StartSession(DateTimeOffset.Now.AddMinutes(-20), "Interlagos", "Ferrari 488 GT3", "Race", "Demo");
        store.SaveLap(session, Lap(1, new[] { 30.0, 31.0, 30.0 }, 2.40));
        store.SaveLap(session, Lap(2, new[] { 29.5, 30.0, 29.5 }, 2.50));
        store.SaveLap(session, Lap(3, new[] { 30.5, 30.2, 30.0 }, 2.45));
        store.EndSession(session, DateTimeOffset.Now, 3, 89.0);

        var summary = store.Summary("Ferrari 488 GT3", "Interlagos");

        Assert.Equal(3, summary.Laps);
        Assert.Equal(89.0, summary.BestLapSec!.Value, 3);
        Assert.NotNull(summary.BestLapAt);
        Assert.Equal(2.45, summary.AverageFuelPerLap!.Value, 3);
        Assert.Equal(1, summary.WorstSectorUsually);   // perde mais no primeiro setor
        Assert.Equal(3, summary.SectorCount);
    }

    [Fact]
    public void OutroCarroOuPista_NaoMistura()
    {
        using var store = new LapHistoryStore(_file);
        var session = store.StartSession(DateTimeOffset.Now, "Interlagos", "Ferrari 488 GT3", "Race", "Demo");
        store.SaveLap(session, Lap(1, new[] { 30.0, 30.0, 30.0 }, 2.4));

        Assert.Equal(0, store.Summary("Outro Carro", "Interlagos").Laps);
        Assert.Equal(0, store.Summary("Ferrari 488 GT3", "Outra Pista").Laps);
        Assert.Equal(1, store.Summary("Ferrari 488 GT3", "Interlagos").Laps);
    }

    [Fact]
    public void PersisteEntreSessoesDoApp()
    {
        using (var store = new LapHistoryStore(_file))
        {
            var session = store.StartSession(DateTimeOffset.Now, "Interlagos", "Ferrari 488 GT3", "Race", "Demo");
            store.SaveLap(session, Lap(1, new[] { 30.0, 30.0, 30.0 }, 2.4));
            store.EndSession(session, DateTimeOffset.Now, 1, 90.0);
        }

        using var reopened = new LapHistoryStore(_file);
        var summary = reopened.Summary("Ferrari 488 GT3", "Interlagos");

        Assert.Equal(1, summary.Laps);
        Assert.Equal(90.0, summary.BestLapSec!.Value, 3);
        Assert.Equal(2.4, summary.AverageFuelPerLap!.Value, 3);
    }

    [Fact]
    public void PerfilCompletoEContado()
    {
        using var store = new LapHistoryStore(_file);
        var session = store.StartSession(DateTimeOffset.Now, "Interlagos", "Ferrari 488 GT3", "Race", "Demo");
        store.SaveLap(session, Lap(1, new[] { 30.0, 30.0, 30.0 }, 2.4));

        using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_file}");
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM lap_points";
        Assert.Equal(101L, (long)cmd.ExecuteScalar()!);
    }
}
