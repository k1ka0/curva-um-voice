using System.IO.MemoryMappedFiles;
using System.Text;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Telemetry;

/// <summary>
/// Leitura da telemetria do iRacing pela memoria compartilhada oficial
/// "Local\IRSDKMemMapFileName". Somente leitura: nenhum processo do simulador
/// e tocado, nenhuma DLL e injetada.
/// </summary>
public sealed class IRacingSdkSource : ITelemetrySource, IDisposable
{
    public const string MemMapName = @"Local\IRSDKMemMapFileName";
    private const int HeaderBytes = 160;
    private const int VarHeaderSize = 144;
    private const int MaxVars = 4096;

    private readonly string _memMapName;
    private readonly byte[] _header = new byte[HeaderBytes];
    private byte[] _row = Array.Empty<byte>();
    private readonly Dictionary<string, VarInfo> _vars = new(StringComparer.Ordinal);

    private MemoryMappedFile? _file;
    private MemoryMappedViewAccessor? _view;
    private int _varBufBase;
    private int _bufLen;
    private int _numBuf;
    private double[]? _sectorStarts;
    private int _lastSessionInfoUpdate = -1;
    private SessionYaml? _session;
    private DateTime _lastOpenAttempt = DateTime.MinValue;

    public IRacingSdkSource(string memMapName = MemMapName)
    {
        _memMapName = memMapName;
    }

    public SourceMode Mode => SourceMode.IRacing;
    public string? LastError { get; private set; }
    public bool IsOpen => _view is not null;
    public int HeaderLayout { get; private set; } = 0; // 44 = classico, 48 = estendido

    public TelemetrySnapshot Read()
    {
        if (_view is null && !TryOpen())
        {
            return new TelemetrySnapshot
            {
                Mode = SourceMode.Disconnected,
            };
        }

        try
        {
            return ReadCore();
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Close(null);
            return new TelemetrySnapshot { Mode = SourceMode.Disconnected };
        }
    }

    private bool TryOpen()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastOpenAttempt).TotalMilliseconds < 2000) return false;
        _lastOpenAttempt = now;

        try
        {
            var file = MemoryMappedFile.OpenExisting(_memMapName, MemoryMappedFileRights.Read);
            _file = file;
            _view = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            _vars.Clear();
            _lastSessionInfoUpdate = -1;
            _session = null;
            _varBufBase = 0;
            return true;
        }
        catch (FileNotFoundException)
        {
            LastError = "iRacing nao esta rodando (memoria compartilhada ausente).";
            return false;
        }
        catch (TimeoutException)
        {
            LastError = "Memoria compartilhada do iRacing indisponivel no momento.";
            return false;
        }
    }

    private TelemetrySnapshot ReadCore()
    {
        var view = _view!;
        view.ReadArray(0, _header, 0, HeaderBytes);

        var status = BitConverter.ToInt32(_header, 4);
        if ((status & 1) == 0)
        {
            return new TelemetrySnapshot { Mode = SourceMode.Disconnected };
        }

        var numVars = BitConverter.ToInt32(_header, 24);
        var varHeaderOffset = BitConverter.ToInt32(_header, 28);
        _numBuf = BitConverter.ToInt32(_header, 32);
        _bufLen = BitConverter.ToInt32(_header, 36);

        if (_varBufBase == 0)
        {
            _varBufBase = DetectVarBufBase(view);
            HeaderLayout = _varBufBase;
            _vars.Clear();
            ReadVarHeaders(view, numVars, varHeaderOffset);
            if (_vars.Count == 0)
            {
                throw new InvalidOperationException("Nenhum cabecalho de variavel legivel na memoria compartilhada.");
            }
        }

        var curBuf = _header[_varBufBase - 4];
        if (curBuf >= _numBuf) curBuf = 0;
        var bufOffset = BitConverter.ToInt32(_header, _varBufBase + curBuf * 16 + 4);
        if (bufOffset <= 0 || bufOffset + _bufLen > view.Capacity)
        {
            throw new InvalidOperationException("Buffer de dados fora dos limites da memoria compartilhada.");
        }

        if (_row.Length != _bufLen) _row = new byte[_bufLen];
        view.ReadArray(bufOffset, _row, 0, _bufLen);

        var sessionInfoUpdate = BitConverter.ToInt32(_header, 12);
        if (sessionInfoUpdate != _lastSessionInfoUpdate)
        {
            _lastSessionInfoUpdate = sessionInfoUpdate;
            var len = BitConverter.ToInt32(_header, 16);
            var offset = BitConverter.ToInt32(_header, 20);
            if (len > 0 && offset > 0 && offset + len <= view.Capacity)
            {
                var buffer = new byte[len];
                view.ReadArray(offset, buffer, 0, len);
                var yaml = Encoding.UTF8.GetString(buffer).TrimEnd('\0');
                _session = SessionYaml.Parse(yaml);
                _sectorStarts = _session?.SplitTimeInfo?.Sectors is { Count: >= 2 } sectors
                    ? sectors.OrderBy(x => x.SectorStartPct).Select(x => x.SectorStartPct).ToArray()
                    : null;
            }
        }

        return BuildSnapshot();
    }

    private int DetectVarBufBase(MemoryMappedViewAccessor view)
    {
        var candidate = 48;
        if (IsPlausibleLayout(view, candidate)) return candidate;
        candidate = 44;
        if (IsPlausibleLayout(view, candidate)) return candidate;
        throw new InvalidOperationException("Layout do cabecalho da SDK nao reconhecido (nem 44 nem 48).");
    }

    private bool IsPlausibleLayout(MemoryMappedViewAccessor view, int baseOffset)
    {
        var numBuf = BitConverter.ToInt32(_header, 32);
        var bufLen = BitConverter.ToInt32(_header, 36);
        if (numBuf < 1 || numBuf > 4 || bufLen <= 0 || bufLen > 4 * 1024 * 1024) return false;
        var curBuf = _header[baseOffset - 4];
        if (curBuf >= numBuf) return false;

        for (var i = 0; i < numBuf; i++)
        {
            var bufOffset = BitConverter.ToInt32(_header, baseOffset + i * 16 + 4);
            if (bufOffset <= 0 || bufOffset % 16 != 0) return false;
            if (bufOffset + bufLen > view.Capacity) return false;
        }

        return true;
    }

    private void ReadVarHeaders(MemoryMappedViewAccessor view, int numVars, int varHeaderOffset)
    {
        if (numVars <= 0 || numVars > MaxVars || varHeaderOffset <= 0) return;
        var total = numVars * VarHeaderSize;
        if (varHeaderOffset + total > view.Capacity) return;

        var raw = new byte[total];
        view.ReadArray(varHeaderOffset, raw, 0, total);

        for (var i = 0; i < numVars; i++)
        {
            var o = i * VarHeaderSize;
            var type = BitConverter.ToInt32(raw, o);
            var offset = BitConverter.ToInt32(raw, o + 4);
            var count = BitConverter.ToInt32(raw, o + 8);
            var name = ReadFixedString(raw, o + 16, 32);
            if (name.Length == 0) continue;
            _vars[name] = new VarInfo(type, offset, count);
        }
    }

    private static string ReadFixedString(byte[] buffer, int offset, int length)
    {
        var end = Array.IndexOf(buffer, (byte)0, offset, length);
        var len = end < 0 ? length : end - offset;
        return Encoding.UTF8.GetString(buffer, offset, Math.Max(0, len)).Trim();
    }

    public bool HasVar(string name) => _vars.ContainsKey(name);

    private double? F(string name)
    {
        if (!_vars.TryGetValue(name, out var info)) return null;
        if (info.Type == 4) return BitConverter.ToSingle(_row, info.Offset);
        if (info.Type == 5) return BitConverter.ToDouble(_row, info.Offset);
        if (info.Type is 2 or 3) return BitConverter.ToInt32(_row, info.Offset);
        return null;
    }

    private int? I(string name)
    {
        if (!_vars.TryGetValue(name, out var info)) return null;
        if (info.Type is 2 or 3) return BitConverter.ToInt32(_row, info.Offset);
        if (info.Type == 4) return (int)BitConverter.ToSingle(_row, info.Offset);
        return null;
    }

    private bool? B(string name)
    {
        if (!_vars.TryGetValue(name, out var info)) return null;
        if (info.Type == 1) return _row[info.Offset] != 0;
        if (info.Type == 2) return BitConverter.ToInt32(_row, info.Offset) != 0;
        return null;
    }

    private double[]? DoubleArr(string name)
    {
        if (!_vars.TryGetValue(name, out var info) || info.Count <= 0) return null;
        var size = info.Type switch { 4 => 4, 5 => 8, _ => 0 };
        if (size == 0 || info.Offset + info.Count * size > _row.Length) return null;
        var arr = new double[info.Count];
        for (var i = 0; i < info.Count; i++)
        {
            var o = info.Offset + i * size;
            arr[i] = info.Type == 4 ? BitConverter.ToSingle(_row, o) : BitConverter.ToDouble(_row, o);
        }

        return arr;
    }

    private int[]? IntArr(string name)
    {
        if (!_vars.TryGetValue(name, out var info) || info.Count <= 0) return null;
        if (info.Offset + info.Count * 4 > _row.Length) return null;
        var arr = new int[info.Count];
        for (var i = 0; i < info.Count; i++)
        {
            var o = info.Offset + i * 4;
            arr[i] = info.Type == 4 ? (int)BitConverter.ToSingle(_row, o) : BitConverter.ToInt32(_row, o);
        }

        return arr;
    }

    private bool[]? BoolArr(string name)
    {
        if (!_vars.TryGetValue(name, out var info) || info.Count <= 0) return null;
        if (info.Type == 1 && info.Offset + info.Count <= _row.Length)
        {
            var arr = new bool[info.Count];
            for (var i = 0; i < info.Count; i++) arr[i] = _row[info.Offset + i] != 0;
            return arr;
        }

        if (info.Type == 2 && info.Offset + info.Count * 4 <= _row.Length)
        {
            var arr = new bool[info.Count];
            for (var i = 0; i < info.Count; i++) arr[i] = BitConverter.ToInt32(_row, info.Offset + i * 4) != 0;
            return arr;
        }

        return null;
    }

    private static string[]? DriverTextArray(SessionYaml? session, Func<SessionYaml.DriverEntry, string?> pick)
    {
        var drivers = session?.DriverInfo?.Drivers;
        if (drivers is not { Count: > 0 }) return null;
        var max = drivers.Max(d => d.CarIdx);
        if (max is < 0 or > 128) return null;
        var arr = new string[max + 1];
        for (var i = 0; i < arr.Length; i++) arr[i] = "";
        foreach (var d in drivers.Where(d => d.CarIdx is >= 0 and <= 128))
        {
            arr[d.CarIdx] = (pick(d) ?? "").Trim();
        }

        return arr;
    }

    private static int[]? DriverIntArray(SessionYaml? session, Func<SessionYaml.DriverEntry, int?> pick)
    {
        var drivers = session?.DriverInfo?.Drivers;
        if (drivers is not { Count: > 0 }) return null;
        var max = drivers.Max(d => d.CarIdx);
        if (max is < 0 or > 128) return null;
        var arr = new int[max + 1];
        foreach (var d in drivers.Where(d => d.CarIdx is >= 0 and <= 128))
        {
            arr[d.CarIdx] = pick(d) ?? 0;
        }

        return arr;
    }

    private TelemetrySnapshot BuildSnapshot()
    {
        var session = _session;
        var currentSession = session?.SessionInfo?.Sessions?
            .FirstOrDefault(x => x.SessionNum == session.SessionInfo!.CurrentSessionNum);
        var typeText = currentSession?.SessionType ?? "";
        var driverIdx = session?.DriverInfo?.DriverCarIdx ?? 0;
        var driver = session?.DriverInfo?.Drivers?.FirstOrDefault(d => d.CarIdx == driverIdx);

        var speed = F("Speed");
        var sessionLapsTotal = currentSession?.SessionLaps is null ? null : ParseLaps(currentSession.SessionLaps);

        return new TelemetrySnapshot
        {
            Mode = SourceMode.IRacing,
            Timestamp = DateTimeOffset.Now,
            TrackName = session?.WeekendInfo?.TrackDisplayName ?? session?.WeekendInfo?.TrackName ?? "",
            CarName = driver?.CarScreenName ?? "",
            SessionKind = ParseSessionKind(typeText),
            SessionType = typeText,
            SpeedKmh = speed is null ? null : speed.Value * 3.6,
            Rpm = F("RPM"),
            Gear = F("Gear"),
            Throttle = F("Throttle"),
            Brake = F("Brake"),
            FuelLiters = F("FuelLevel"),
            FuelPct = F("FuelLevelPct"),
            FuelUsePerHour = F("FuelUsePerHour"),
            FuelTankMaxLiters = session?.DriverInfo?.DriverCarFuelMaxLtr,
            TrackTempC = F("TrackTemp"),
            AirTempC = F("AirTemp"),
            LatAccel = F("LatAccel"),
            LongAccel = F("LongAccel"),
            SteeringRad = F("SteeringWheelAngle"),
            Lat = F("Lat"),
            Lon = F("Lon"),
            OilPress = F("OilPress"),
            WaterTempC = F("WaterTemp"),
            OilTempC = F("OilTemp"),
            TrackWetness = I("TrackWetness"),
            Precipitation = F("Precipitation"),
            Lap = I("Lap"),
            LapDistPct = F("LapDistPct"),
            LapCurrentSec = F("LapCurrentLapTime"),
            LapLastSec = F("LapLastLapTime"),
            LapBestSec = F("LapBestLapTime"),
            Position = I("PlayerCarPosition"),
            ClassPosition = I("PlayerCarClassPosition"),
            TotalCars = session?.DriverInfo?.Drivers?.Count,
            SessionTimeSec = F("SessionTime"),
            SessionTimeRemainSec = F("SessionTimeRemain"),
            SessionLapsRemain = I("SessionLapsRemain"),
            SessionLapsRemainEx = I("SessionLapsRemainEx"),
            SessionLapsTotal = sessionLapsTotal,
            OnTrack = B("IsOnTrack") ?? false,
            OnPitRoad = B("OnPitRoad") ?? false,
            InGarage = B("IsInGarage") ?? false,
            Flags = (uint)(I("SessionFlags") ?? 0),
            PitSvcFlags = I("PitSvFlags"),
            PitSvcFuelLiters = F("PitSvFuel"),
            FastRepairAvailable = I("FastRepairAvailable"),
            TireCompound = I("PlayerTireCompound"),
            EngineWarnings = I("EngineWarnings"),
            TrackLengthKm = ParseTrackLengthKm(session?.WeekendInfo?.TrackLength),
            SectorStartPcts = _sectorStarts,
            PlayerCarIdx = driverIdx,
            CarIdxLapDistPct = DoubleArr("CarIdxLapDistPct"),
            CarIdxLastLapTime = DoubleArr("CarIdxLastLapTime"),
            CarIdxPosition = IntArr("CarIdxPosition"),
            CarIdxClassPosition = IntArr("CarIdxClassPosition"),
            CarIdxTrackSurface = IntArr("CarIdxTrackSurface"),
            CarIdxOnPitRoad = BoolArr("CarIdxOnPitRoad"),
            CarIdxF2Time = DoubleArr("CarIdxF2Time"),
            CarIdxDriverName = DriverTextArray(session, d => d.UserName),
            CarIdxCarNumber = DriverTextArray(session, d => d.CarNumber),
            CarIdxClassId = DriverIntArray(session, d => d.CarClassID),
            PlayerClassId = driver?.CarClassID,
            CarLeftRight = I("CarLeftRight"),
            IncidentCount = I("PlayerCarMyIncidentCount"),
            IncidentLimit = ParseIncidentLimit(session?.WeekendInfo?.WeekendOptions?.IncidentLimit),
            PitRepairLeftSec = F("PitRepairLeft"),
            PitOptRepairLeftSec = F("PitOptRepairLeft"),
            TowTimeSec = F("PlayerCarTowTime"),
        };
    }

    /// <summary>IncidentLimit do YAML: numero &gt; 0 ou "unlimited" (null).</summary>
    public static int? ParseIncidentLimit(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim().Trim('"');
        if (v.StartsWith("unlimited", StringComparison.OrdinalIgnoreCase)) return null;
        return int.TryParse(v, out var n) && n > 0 ? n : null;
    }

    public static int? ParseLaps(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var first = value.Trim().Split(' ', 2)[0];
        return int.TryParse(first, out var laps) ? laps : null;
    }

    public static double? ParseTrackLengthKm(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var first = value.Trim().Split(' ', 2)[0].Replace(',', '.');
        return double.TryParse(first, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var km)
            ? km
            : null;
    }

    public static SessionKind ParseSessionKind(string? sessionType)
    {
        var t = (sessionType ?? "").Trim().ToLowerInvariant();
        if (t.Length == 0) return SessionKind.Unknown;
        if (t.Contains("race")) return SessionKind.Race;
        if (t.Contains("qual")) return SessionKind.Qualify;
        if (t.Contains("warm")) return SessionKind.Warmup;
        if (t.Contains("test")) return SessionKind.Test;
        if (t.Contains("practice")) return SessionKind.Practice;
        return SessionKind.Unknown;
    }

    public void Close(string? error)
    {
        if (error is not null) LastError = error;
        _view?.Dispose();
        _file?.Dispose();
        _view = null;
        _file = null;
        _varBufBase = 0;
        _vars.Clear();
        _row = Array.Empty<byte>();
        _session = null;
        _lastSessionInfoUpdate = -1;
        _lastOpenAttempt = DateTime.UtcNow;
    }

    public void Dispose() => Close(null);

    private readonly record struct VarInfo(int Type, int Offset, int Count);
}
