using System.Globalization;
using System.Text.Json;
using iRacingAssist.Core.Analysis;
using Microsoft.Data.Sqlite;

namespace iRacingAssist.History;

/// <summary>
/// Historico em SQLite (docs/013): sessoes, voltas (tempo, validade, combustivel, setores)
/// e o perfil de 101 pontos por volta. Fica em %LOCALAPPDATA%\iRacingAssistAI\history.db.
/// </summary>
public sealed class LapHistoryStore : IDisposable
{
    private readonly SqliteConnection _db;
    private readonly object _lock = new();

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iRacingAssistAI", "history.db");

    public LapHistoryStore(string? path = null)
    {
        var file = string.IsNullOrWhiteSpace(path) ? DefaultPath : path;
        if (!string.Equals(file, ":memory:", StringComparison.OrdinalIgnoreCase))
        {
            var dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        }

        _db = new SqliteConnection($"Data Source={file}");
        _db.Open();
        CreateSchema();
    }

    public string DatabasePath => _db.DataSource;

    private void CreateSchema()
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS sessions (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                started_at TEXT NOT NULL,
                ended_at TEXT,
                track TEXT NOT NULL DEFAULT '',
                car TEXT NOT NULL DEFAULT '',
                session_kind TEXT NOT NULL DEFAULT '',
                sim_mode TEXT NOT NULL DEFAULT '',
                laps INTEGER NOT NULL DEFAULT 0,
                best_lap_sec REAL
            );

            CREATE TABLE IF NOT EXISTS laps (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                session_id INTEGER NOT NULL REFERENCES sessions(id),
                lap_number INTEGER NOT NULL,
                lap_time_sec REAL NOT NULL,
                valid INTEGER NOT NULL DEFAULT 1,
                fuel_used REAL,
                sector_times TEXT,
                recorded_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS lap_points (
                lap_id INTEGER NOT NULL REFERENCES laps(id),
                pct INTEGER NOT NULL,
                speed_kmh REAL NOT NULL,
                throttle REAL NOT NULL,
                brake REAL NOT NULL,
                gear INTEGER NOT NULL,
                t_sec REAL NOT NULL
            );

            CREATE INDEX IF NOT EXISTS idx_laps_session ON laps(session_id);
            CREATE INDEX IF NOT EXISTS idx_laps_car_track ON laps(lap_time_sec);
            CREATE INDEX IF NOT EXISTS idx_points_lap ON lap_points(lap_id, pct);
            """;
        cmd.ExecuteNonQuery();
    }

    public long StartSession(DateTimeOffset startedAt, string track, string car, string sessionKind, string simMode)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = """
                INSERT INTO sessions (started_at, track, car, session_kind, sim_mode)
                VALUES ($started, $track, $car, $kind, $mode);
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$started", startedAt.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$track", track ?? "");
            cmd.Parameters.AddWithValue("$car", car ?? "");
            cmd.Parameters.AddWithValue("$kind", sessionKind ?? "");
            cmd.Parameters.AddWithValue("$mode", simMode ?? "");
            return (long)(cmd.ExecuteScalar() ?? 0L);
        }
    }

    public long SaveLap(long sessionId, LapRecord lap, DateTimeOffset? recordedAt = null)
    {
        lock (_lock)
        {
            using var tx = _db.BeginTransaction();
            long lapId;
            using (var cmd = _db.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO laps (session_id, lap_number, lap_time_sec, valid, fuel_used, sector_times, recorded_at)
                    VALUES ($session, $number, $time, $valid, $fuel, $sectors, $at);
                    SELECT last_insert_rowid();
                    """;
                cmd.Parameters.AddWithValue("$session", sessionId);
                cmd.Parameters.AddWithValue("$number", lap.LapNumber);
                cmd.Parameters.AddWithValue("$time", lap.LapTimeSec);
                cmd.Parameters.AddWithValue("$valid", lap.Valid ? 1 : 0);
                cmd.Parameters.AddWithValue("$fuel", (object?)lap.FuelUsedLiters ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$sectors", JsonSerializer.Serialize(lap.SectorTimesSec));
                cmd.Parameters.AddWithValue("$at", (recordedAt ?? lap.RecordedAt).ToString("O", CultureInfo.InvariantCulture));
                lapId = (long)(cmd.ExecuteScalar() ?? 0L);
            }

            if (lap.Points.Length > 0)
            {
                using var point = _db.CreateCommand();
                point.Transaction = tx;
                point.CommandText = """
                    INSERT INTO lap_points (lap_id, pct, speed_kmh, throttle, brake, gear, t_sec)
                    VALUES ($lap, $pct, $speed, $throttle, $brake, $gear, $t);
                    """;
                var pLap = point.Parameters.Add("$lap", SqliteType.Integer);
                var pPct = point.Parameters.Add("$pct", SqliteType.Integer);
                var pSpeed = point.Parameters.Add("$speed", SqliteType.Real);
                var pThrottle = point.Parameters.Add("$throttle", SqliteType.Real);
                var pBrake = point.Parameters.Add("$brake", SqliteType.Real);
                var pGear = point.Parameters.Add("$gear", SqliteType.Integer);
                var pTime = point.Parameters.Add("$t", SqliteType.Real);
                pLap.Value = lapId;
                point.Prepare();
                foreach (var sample in lap.Points)
                {
                    pPct.Value = sample.Pct;
                    pSpeed.Value = sample.SpeedKmh;
                    pThrottle.Value = sample.Throttle;
                    pBrake.Value = sample.Brake;
                    pGear.Value = sample.Gear;
                    pTime.Value = sample.TimeSec;
                    point.ExecuteNonQuery();
                }
            }

            tx.Commit();
            return lapId;
        }
    }

    public void EndSession(long sessionId, DateTimeOffset endedAt, int laps, double? bestLapSec)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = """
                UPDATE sessions SET ended_at = $ended, laps = $laps, best_lap_sec = $best WHERE id = $id;
                """;
            cmd.Parameters.AddWithValue("$ended", endedAt.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$laps", laps);
            cmd.Parameters.AddWithValue("$best", (object?)bestLapSec ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$id", sessionId);
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>Resumo do historico para carro + pista (usado pelas respostas e pela estrategia).</summary>
    public LapHistorySummary Summary(string car, string track)
    {
        lock (_lock)
        {
            int laps = 0;
            double? best = null;
            DateTimeOffset? bestAt = null;
            double? averageFuel = null;

            using (var cmd = _db.CreateCommand())
            {
                cmd.CommandText = """
                    SELECT COUNT(*),
                           MIN(CASE WHEN l.valid = 1 THEN l.lap_time_sec END),
                           AVG(CASE WHEN l.valid = 1 AND l.fuel_used > 0.01 THEN l.fuel_used END)
                    FROM laps l JOIN sessions s ON s.id = l.session_id
                    WHERE s.car = $car AND s.track = $track AND l.lap_time_sec > 0;
                    """;
                cmd.Parameters.AddWithValue("$car", car ?? "");
                cmd.Parameters.AddWithValue("$track", track ?? "");
                using var reader = cmd.ExecuteReader();
                if (reader.Read())
                {
                    laps = reader.GetInt32(0);
                    best = reader.IsDBNull(1) ? null : reader.GetDouble(1);
                    averageFuel = reader.IsDBNull(2) ? null : reader.GetDouble(2);
                }
            }

            if (best is not null)
            {
                using var when = _db.CreateCommand();
                when.CommandText = """
                    SELECT l.recorded_at FROM laps l JOIN sessions s ON s.id = l.session_id
                    WHERE s.car = $car AND s.track = $track AND l.valid = 1
                    ORDER BY l.lap_time_sec ASC LIMIT 1;
                    """;
                when.Parameters.AddWithValue("$car", car ?? "");
                when.Parameters.AddWithValue("$track", track ?? "");
                var text = when.ExecuteScalar() as string;
                if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
                {
                    bestAt = parsed;
                }
            }

            var storedLaps = ValidLaps(car ?? "", track ?? "", 200);
            int? worstSector = null;
            var bestLap = DrivingPerformanceAnalyzer.BestValid(storedLaps);
            if (bestLap is not null)
            {
                worstSector = DrivingPerformanceAnalyzer.UsualWorstSector(storedLaps, bestLap);
            }

            return new LapHistorySummary
            {
                Laps = laps,
                BestLapSec = best,
                BestLapAt = bestAt,
                AverageFuelPerLap = averageFuel,
                WorstSectorUsually = worstSector,
                SectorCount = storedLaps.Count > 0 ? storedLaps[0].SectorTimesSec.Length : null,
            };
        }
    }

    /// <summary>Voltas validas guardadas (sem o perfil de pontos) para o carro e a pista.</summary>
    public IReadOnlyList<LapRecord> ValidLaps(string car, string track, int limit = 200)
    {
        lock (_lock)
        {
            var result = new List<LapRecord>();
            using var cmd = _db.CreateCommand();
            cmd.CommandText = """
                SELECT l.lap_number, l.lap_time_sec, l.fuel_used, l.sector_times, l.recorded_at
                FROM laps l JOIN sessions s ON s.id = l.session_id
                WHERE s.car = $car AND s.track = $track AND l.valid = 1 AND l.lap_time_sec > 0
                ORDER BY l.id DESC LIMIT $limit;
                """;
            cmd.Parameters.AddWithValue("$car", car ?? "");
            cmd.Parameters.AddWithValue("$track", track ?? "");
            cmd.Parameters.AddWithValue("$limit", limit);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                double[] sectors;
                try
                {
                    sectors = JsonSerializer.Deserialize<double[]>(reader.IsDBNull(3) ? "[]" : reader.GetString(3)) ?? Array.Empty<double>();
                }
                catch (JsonException)
                {
                    sectors = Array.Empty<double>();
                }

                result.Add(new LapRecord
                {
                    LapNumber = reader.GetInt32(0),
                    LapTimeSec = reader.GetDouble(1),
                    Valid = true,
                    FuelUsedLiters = reader.IsDBNull(2) ? null : reader.GetDouble(2),
                    SectorTimesSec = sectors,
                });
            }

            return result;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _db.Close();
            _db.Dispose();
        }
    }
}
