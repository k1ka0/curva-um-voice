using System.Globalization;
using System.Text.Json;
using iRacingAssist.Core.Analysis;
using Microsoft.Data.Sqlite;

namespace iRacingAssist.History;

/// <summary>Sessao gravada no historico (linha da lista de relatorios).</summary>
public sealed record HistorySession(
    long Id,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    string Track,
    string Car,
    string SessionKind,
    string SimMode,
    int Laps,
    double? BestLapSec,
    bool HasCorners);

/// <summary>
/// Historico em SQLite (docs/013): sessoes, voltas (tempo, validade, combustivel, setores)
/// e o perfil de 101 pontos por volta. Fica em %LOCALAPPDATA%\iRacingAssistAI\history.db.
/// </summary>
public sealed class LapHistoryStore : IDisposable
{
    private readonly SqliteConnection _db;
    private readonly object _lock = new();

    public static string DefaultPath => iRacingAssist.Core.Config.AppPaths.HistoryFile;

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

            CREATE TABLE IF NOT EXISTS corner_stats (
                lap_id INTEGER NOT NULL REFERENCES laps(id),
                idx INTEGER NOT NULL,
                start_pct REAL NOT NULL DEFAULT 0,
                brake_start_pct REAL NOT NULL,
                brake_start_m REAL NOT NULL,
                brake_start_speed REAL NOT NULL,
                brake_time REAL NOT NULL,
                max_brake REAL NOT NULL,
                brake_at_apex REAL NOT NULL DEFAULT 0,
                entry_pct REAL NOT NULL,
                entry_speed REAL NOT NULL,
                apex_pct REAL NOT NULL,
                apex_speed REAL NOT NULL,
                exit_pct REAL NOT NULL,
                exit_speed REAL NOT NULL,
                pickup_m REAL NOT NULL,
                time_sec REAL NOT NULL,
                entry_lat_g REAL NOT NULL DEFAULT 0,
                exit_long_g REAL NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS lap_traces (
                lap_id INTEGER NOT NULL REFERENCES laps(id),
                seq INTEGER NOT NULL,
                t_sec REAL NOT NULL,
                pct REAL NOT NULL,
                speed_kmh REAL NOT NULL,
                brake REAL NOT NULL,
                throttle REAL NOT NULL,
                steer REAL NOT NULL,
                gear INTEGER NOT NULL,
                lat_g REAL NOT NULL,
                long_g REAL NOT NULL,
                lat REAL NOT NULL,
                lon REAL NOT NULL
            );

            CREATE TABLE IF NOT EXISTS coach_preferences (
                track TEXT NOT NULL,
                corner INTEGER NOT NULL,
                muted_at TEXT NOT NULL,
                PRIMARY KEY (track, corner)
            );

            CREATE INDEX IF NOT EXISTS idx_laps_session ON laps(session_id);
            CREATE INDEX IF NOT EXISTS idx_laps_car_track ON laps(lap_time_sec);
            CREATE INDEX IF NOT EXISTS idx_points_lap ON lap_points(lap_id, pct);
            CREATE INDEX IF NOT EXISTS idx_corners_lap ON corner_stats(lap_id, idx);
            CREATE INDEX IF NOT EXISTS idx_traces_lap ON lap_traces(lap_id, seq);
            """;
        cmd.ExecuteNonQuery();
    }

    /// <summary>Curvas silenciadas do coach nesta pista ("essa curva e meu jeito").</summary>
    public IReadOnlySet<int> LoadMutedCorners(string track)
    {
        lock (_lock)
        {
            var set = new HashSet<int>();
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "SELECT corner FROM coach_preferences WHERE track = $track;";
            cmd.Parameters.AddWithValue("$track", track ?? "");
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) set.Add(reader.GetInt32(0));
            return set;
        }
    }

    public void SetCornerMuted(string track, int corner, bool muted)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            if (muted)
            {
                cmd.CommandText = "INSERT OR REPLACE INTO coach_preferences(track, corner, muted_at) VALUES ($track, $corner, $at);";
                cmd.Parameters.AddWithValue("$at", DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture));
            }
            else
            {
                cmd.CommandText = "DELETE FROM coach_preferences WHERE track = $track AND corner = $corner;";
            }

            cmd.Parameters.AddWithValue("$track", track ?? "");
            cmd.Parameters.AddWithValue("$corner", corner);
            cmd.ExecuteNonQuery();
        }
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

            if (lap.Corners.Length > 0)
            {
                using var corner = _db.CreateCommand();
                corner.Transaction = tx;
                corner.CommandText = """
                    INSERT INTO corner_stats (lap_id, idx, start_pct, brake_start_pct, brake_start_m, brake_start_speed,
                        brake_time, max_brake, brake_at_apex, entry_pct, entry_speed, apex_pct, apex_speed, exit_pct, exit_speed,
                        pickup_m, time_sec, entry_lat_g, exit_long_g)
                    VALUES ($lap, $idx, $start, $bsp, $bsm, $bss, $bt, $mb, $baa, $ep, $es, $ap, $as, $xp, $xs, $pk, $t, $lg, $lgx);
                    """;
                var cLap = corner.Parameters.Add("$lap", SqliteType.Integer);
                var cIdx = corner.Parameters.Add("$idx", SqliteType.Integer);
                var cStart = corner.Parameters.Add("$start", SqliteType.Real);
                var cBsp = corner.Parameters.Add("$bsp", SqliteType.Real);
                var cBsm = corner.Parameters.Add("$bsm", SqliteType.Real);
                var cBss = corner.Parameters.Add("$bss", SqliteType.Real);
                var cBt = corner.Parameters.Add("$bt", SqliteType.Real);
                var cMb = corner.Parameters.Add("$mb", SqliteType.Real);
                var cBaa = corner.Parameters.Add("$baa", SqliteType.Real);
                var cEp = corner.Parameters.Add("$ep", SqliteType.Real);
                var cEs = corner.Parameters.Add("$es", SqliteType.Real);
                var cAp = corner.Parameters.Add("$ap", SqliteType.Real);
                var cAs = corner.Parameters.Add("$as", SqliteType.Real);
                var cXp = corner.Parameters.Add("$xp", SqliteType.Real);
                var cXs = corner.Parameters.Add("$xs", SqliteType.Real);
                var cPk = corner.Parameters.Add("$pk", SqliteType.Real);
                var cT = corner.Parameters.Add("$t", SqliteType.Real);
                var cLg = corner.Parameters.Add("$lg", SqliteType.Real);
                var cLgx = corner.Parameters.Add("$lgx", SqliteType.Real);
                cLap.Value = lapId;
                corner.Prepare();
                foreach (var c in lap.Corners)
                {
                    cIdx.Value = c.Index;
                    cStart.Value = c.StartPct;
                    cBsp.Value = c.BrakeStartPct;
                    cBsm.Value = c.BrakeStartMeters;
                    cBss.Value = c.BrakeStartSpeedKmh;
                    cBt.Value = c.BrakeTimeSec;
                    cMb.Value = c.MaxBrake;
                    cBaa.Value = c.BrakeAtApex;
                    cEp.Value = c.EntryPct;
                    cEs.Value = c.EntrySpeedKmh;
                    cAp.Value = c.ApexPct;
                    cAs.Value = c.ApexSpeedKmh;
                    cXp.Value = c.ExitPct;
                    cXs.Value = c.ExitSpeedKmh;
                    cPk.Value = c.ThrottlePickupMeters;
                    cT.Value = c.TimeSec;
                    cLg.Value = c.EntryLatG;
                    cLgx.Value = c.ExitLongG;
                    corner.ExecuteNonQuery();
                }
            }

            if (lap.Trace.Length > 0)
            {
                using var trace = _db.CreateCommand();
                trace.Transaction = tx;
                trace.CommandText = """
                    INSERT INTO lap_traces (lap_id, seq, t_sec, pct, speed_kmh, brake, throttle, steer, gear, lat_g, long_g, lat, lon)
                    VALUES ($lap, $seq, $t, $pct, $speed, $brake, $throttle, $steer, $gear, $latg, $longg, $lat, $lon);
                    """;
                var tLap = trace.Parameters.Add("$lap", SqliteType.Integer);
                var tSeq = trace.Parameters.Add("$seq", SqliteType.Integer);
                var tT = trace.Parameters.Add("$t", SqliteType.Real);
                var tPct = trace.Parameters.Add("$pct", SqliteType.Real);
                var tSpeed = trace.Parameters.Add("$speed", SqliteType.Real);
                var tBrake = trace.Parameters.Add("$brake", SqliteType.Real);
                var tThrottle = trace.Parameters.Add("$throttle", SqliteType.Real);
                var tSteer = trace.Parameters.Add("$steer", SqliteType.Real);
                var tGear = trace.Parameters.Add("$gear", SqliteType.Integer);
                var tLatG = trace.Parameters.Add("$latg", SqliteType.Real);
                var tLongG = trace.Parameters.Add("$longg", SqliteType.Real);
                var tLat = trace.Parameters.Add("$lat", SqliteType.Real);
                var tLon = trace.Parameters.Add("$lon", SqliteType.Real);
                tLap.Value = lapId;
                trace.Prepare();
                var seq = 0;
                foreach (var s in lap.Trace)
                {
                    tSeq.Value = seq++;
                    tT.Value = s.TimeSec;
                    tPct.Value = s.Pct;
                    tSpeed.Value = s.SpeedKmh;
                    tBrake.Value = s.Brake;
                    tThrottle.Value = s.Throttle;
                    tSteer.Value = s.SteerRad;
                    tGear.Value = s.Gear;
                    tLatG.Value = s.LatG;
                    tLongG.Value = s.LongG;
                    tLat.Value = s.LatDeg;
                    tLon.Value = s.LonDeg;
                    trace.ExecuteNonQuery();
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

    /// <summary>Sessões gravadas (mais recentes primeiro) — lista da janela Relatórios.</summary>
    public IReadOnlyList<HistorySession> ListSessions(int limit = 200)
    {
        lock (_lock)
        {
            var list = new List<HistorySession>();
            using var cmd = _db.CreateCommand();
            cmd.CommandText = """
                SELECT s.id, s.started_at, s.ended_at, s.track, s.car, s.session_kind, s.sim_mode,
                       (SELECT COUNT(*) FROM laps l WHERE l.session_id = s.id AND l.lap_time_sec > 0),
                       (SELECT MIN(l.lap_time_sec) FROM laps l WHERE l.session_id = s.id AND l.valid = 1 AND l.lap_time_sec > 0),
                       (SELECT COUNT(*) FROM corner_stats c JOIN laps l2 ON l2.id = c.lap_id WHERE l2.session_id = s.id)
                FROM sessions s
                ORDER BY s.started_at DESC
                LIMIT $limit;
                """;
            cmd.Parameters.AddWithValue("$limit", limit);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var started = DateTimeOffset.TryParse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var s) ? s : DateTimeOffset.MinValue;
                DateTimeOffset? ended = reader.IsDBNull(2) ? null
                    : DateTimeOffset.TryParse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var e) ? e : null;
                list.Add(new HistorySession(
                    reader.GetInt64(0),
                    started,
                    ended,
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.GetString(6),
                    reader.GetInt32(7),
                    reader.IsDBNull(8) ? null : reader.GetDouble(8),
                    reader.GetInt64(9) > 0));
            }

            return list;
        }
    }

    /// <summary>Voltas de uma sessão com setores, curvas e traço (para o relatório e os gráficos).</summary>
    public IReadOnlyList<LapRecord> LoadSessionLaps(long sessionId)
    {
        lock (_lock)
        {
            var laps = new List<LapRecord>();
            var ids = new List<long>();
            using (var cmd = _db.CreateCommand())
            {
                cmd.CommandText = """
                    SELECT id, lap_number, lap_time_sec, valid, fuel_used, sector_times, recorded_at
                    FROM laps WHERE session_id = $session ORDER BY lap_number;
                    """;
                cmd.Parameters.AddWithValue("$session", sessionId);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    double[] sectors;
                    try
                    {
                        sectors = JsonSerializer.Deserialize<double[]>(reader.IsDBNull(5) ? "[]" : reader.GetString(5)) ?? Array.Empty<double>();
                    }
                    catch (JsonException)
                    {
                        sectors = Array.Empty<double>();
                    }

                    ids.Add(reader.GetInt64(0));
                    laps.Add(new LapRecord
                    {
                        LapNumber = reader.GetInt32(1),
                        LapTimeSec = reader.GetDouble(2),
                        Valid = reader.GetInt32(3) != 0,
                        FuelUsedLiters = reader.IsDBNull(4) ? null : reader.GetDouble(4),
                        SectorTimesSec = sectors,
                        RecordedAt = DateTimeOffset.TryParse(reader.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : DateTimeOffset.MinValue,
                    });
                }
            }

            for (var i = 0; i < laps.Count; i++)
            {
                var corners = ReadCorners(ids[i]);
                var trace = ReadTrace(ids[i]);
                if (corners.Count > 0 || trace.Length > 0)
                {
                    laps[i] = laps[i] with { Corners = corners.ToArray(), Trace = trace };
                }
            }

            return laps;
        }
    }

    private List<CornerStat> ReadCorners(long lapId)
    {
        var list = new List<CornerStat>();
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            SELECT idx, start_pct, brake_start_pct, brake_start_m, brake_start_speed, brake_time, max_brake, brake_at_apex,
                   entry_pct, entry_speed, apex_pct, apex_speed, exit_pct, exit_speed, pickup_m, time_sec, entry_lat_g, exit_long_g
            FROM corner_stats WHERE lap_id = $lap ORDER BY idx;
            """;
        cmd.Parameters.AddWithValue("$lap", lapId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new CornerStat
            {
                Index = reader.GetInt32(0),
                StartPct = reader.GetDouble(1),
                BrakeStartPct = reader.GetDouble(2),
                BrakeStartMeters = reader.GetDouble(3),
                BrakeStartSpeedKmh = reader.GetDouble(4),
                BrakeTimeSec = reader.GetDouble(5),
                MaxBrake = reader.GetDouble(6),
                BrakeAtApex = reader.GetDouble(7),
                EntryPct = reader.GetDouble(8),
                EntrySpeedKmh = reader.GetDouble(9),
                ApexPct = reader.GetDouble(10),
                ApexSpeedKmh = reader.GetDouble(11),
                ExitPct = reader.GetDouble(12),
                ExitSpeedKmh = reader.GetDouble(13),
                ThrottlePickupMeters = reader.GetDouble(14),
                TimeSec = reader.GetDouble(15),
                EntryLatG = reader.GetDouble(16),
                ExitLongG = reader.GetDouble(17),
            });
        }

        return list;
    }

    private TraceSample[] ReadTrace(long lapId)
    {
        var list = new List<TraceSample>();
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            SELECT t_sec, pct, speed_kmh, brake, throttle, steer, gear, lat_g, long_g, lat, lon
            FROM lap_traces WHERE lap_id = $lap ORDER BY seq;
            """;
        cmd.Parameters.AddWithValue("$lap", lapId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new TraceSample(
                reader.GetDouble(0), reader.GetDouble(1), reader.GetDouble(2), reader.GetDouble(3), reader.GetDouble(4),
                reader.GetDouble(5), reader.GetInt32(6), reader.GetDouble(7), reader.GetDouble(8), reader.GetDouble(9), reader.GetDouble(10)));
        }

        return list.ToArray();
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
