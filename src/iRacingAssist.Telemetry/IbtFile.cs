using System.IO.MemoryMappedFiles;
using System.Text;
using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Telemetry;

public sealed record IbtVar(string Name, int Type, int Offset, int Count);

/// <summary>
/// Leitura de arquivos .ibt (roteiro de referencia: formato irsdk, cabecalho 112 B + diskSubHeader 32 B
/// + varHeaders 144 B cada + session YAML + quadros de bufLen bytes). Somente leitura.
/// </summary>
public sealed class IbtFile : IDisposable
{
    private readonly MemoryMappedFile _map;
    private readonly MemoryMappedViewAccessor _view;
    private readonly Dictionary<string, IbtVar> _vars = new(StringComparer.Ordinal);
    private readonly byte[] _row;
    private readonly long _dataOffset;
    private readonly int _bufLen;
    private readonly int _records;
    private readonly int _tickRate;
    private readonly double[]? _sectorStarts;
    private readonly SessionYaml? _session;
    private readonly string _sessionType;

    private IbtFile(MemoryMappedFile map, MemoryMappedViewAccessor view, Dictionary<string, IbtVar> vars, byte[] row,
        long dataOffset, int bufLen, int records, int tickRate, SessionYaml? session, string sessionType, double[]? sectorStarts)
    {
        _map = map;
        _view = view;
        _vars = vars;
        _row = row;
        _dataOffset = dataOffset;
        _bufLen = bufLen;
        _records = records;
        _tickRate = tickRate;
        _session = session;
        _sessionType = sessionType;
        _sectorStarts = sectorStarts;
    }

    public int Records => _records;
    public int TickRate => _tickRate;
    public string TrackName => _session?.WeekendInfo?.TrackDisplayName ?? _session?.WeekendInfo?.TrackName ?? "";
    public string CarName { get; private set; } = "";
    public SessionKind SessionKind { get; private set; } = SessionKind.Unknown;
    public double[]? SectorStartPcts => _sectorStarts;
    public string? SessionYamlText { get; private set; }

    public static IbtFile Open(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Arquivo .ibt não encontrado.", path);
        var map = MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        var header = new byte[144];
        view.ReadArray(0, header, 0, header.Length);

        var sessionInfoLen = BitConverter.ToInt32(header, 16);
        var sessionInfoOffset = BitConverter.ToInt32(header, 20);
        var numVars = BitConverter.ToInt32(header, 24);
        var varHeaderOffset = BitConverter.ToInt32(header, 28);
        var bufLen = BitConverter.ToInt32(header, 36);
        var bufOffset = BitConverter.ToInt32(header, 52);          // var_buf[0].bufOffset (entrada de 16 B em 48)
        var recordCount = BitConverter.ToInt32(header, 140);        // diskSubHeader.sessionRecordCount
        var tickRate = BitConverter.ToInt32(header, 8);

        if (numVars <= 0 || numVars > 4096 || bufLen <= 0 || bufLen > 4 * 1024 * 1024 || bufOffset <= 0 || varHeaderOffset <= 0)
        {
            throw new InvalidDataException("Cabeçalho .ibt inválido ou não suportado.");
        }

        var vars = new Dictionary<string, IbtVar>(StringComparer.Ordinal);
        var raw = new byte[numVars * 144];
        view.ReadArray(varHeaderOffset, raw, 0, raw.Length);
        for (var i = 0; i < numVars; i++)
        {
            var at = i * 144;
            var name = Encoding.ASCII.GetString(raw, at + 16, 32).TrimEnd('\0').Trim();
            if (name.Length == 0) continue;
            vars[name] = new IbtVar(name, BitConverter.ToInt32(raw, at), BitConverter.ToInt32(raw, at + 4), BitConverter.ToInt32(raw, at + 8));
        }

        string? yaml = null;
        if (sessionInfoLen > 0 && sessionInfoOffset > 0)
        {
            var buffer = new byte[sessionInfoLen];
            view.ReadArray(sessionInfoOffset, buffer, 0, sessionInfoLen);
            yaml = Encoding.UTF8.GetString(buffer).TrimEnd('\0');
        }

        var session = SessionYaml.Parse(yaml);
        var typeText = session?.SessionInfo?.Sessions?.FirstOrDefault(s => s.SessionNum == (session.SessionInfo?.CurrentSessionNum ?? 0))?.SessionType ?? "";
        var kind = IRacingSdkSource.ParseSessionKind(typeText);
        var sectors = session?.SplitTimeInfo?.Sectors is { Count: >= 2 } list
            ? list.OrderBy(x => x.SectorStartPct).Select(x => x.SectorStartPct).ToArray()
            : null;

        // se o arquivo estiver truncado, le so os quadros completos
        var maxRecords = (int)Math.Max(0, (view.Capacity - bufOffset) / bufLen);
        if (recordCount <= 0 || recordCount > maxRecords) recordCount = maxRecords;

        var file = new IbtFile(map, view, vars, new byte[bufLen], bufOffset, bufLen, recordCount, tickRate, session, typeText, sectors)
        {
            SessionKind = kind,
            SessionYamlText = yaml,
            CarName = ResolveCarName(session),
        };
        return file;
    }

    private static string ResolveCarName(SessionYaml? session)
    {
        var info = session?.DriverInfo;
        if (info?.Drivers is null) return "";
        var idx = info.DriverCarIdx ?? 0;
        return info.Drivers.FirstOrDefault(d => d.CarIdx == idx)?.CarScreenName ?? "";
    }

    public IEnumerable<TelemetrySnapshot> Snapshots()
    {
        for (var i = 0; i < _records; i++)
        {
            _view.ReadArray(_dataOffset + (long)i * _bufLen, _row, 0, _bufLen);
            yield return Build();
        }
    }

    private TelemetrySnapshot Build()
    {
        var speed = F("Speed");
        return new TelemetrySnapshot
        {
            Mode = SourceMode.Ibt,
            Timestamp = DateTimeOffset.Now,
            TrackName = TrackName,
            CarName = CarName,
            SessionKind = SessionKind,
            SessionType = _sessionType,
            SpeedKmh = speed is null ? null : speed.Value * 3.6,
            Rpm = F("RPM"),
            Gear = F("Gear"),
            Throttle = F("Throttle"),
            Brake = F("Brake"),
            FuelLiters = F("FuelLevel"),
            FuelPct = F("FuelLevelPct"),
            FuelUsePerHour = F("FuelUsePerHour"),
            FuelTankMaxLiters = _session?.DriverInfo?.DriverCarFuelMaxLtr,
            TrackTempC = F("TrackTemp"),
            AirTempC = F("AirTemp"),
            LatAccel = F("LatAccel"),
            SteeringRad = F("SteeringWheelAngle"),
            Lat = F("Lat"),
            Lon = F("Lon"),
            LongAccel = F("LongAccel"),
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
            SessionTimeSec = F("SessionTime"),
            SessionTimeRemainSec = F("SessionTimeRemain"),
            SessionLapsRemain = I("SessionLapsRemain"),
            SessionLapsRemainEx = I("SessionLapsRemainEx"),
            OnTrack = B("IsOnTrack") ?? false,
            OnPitRoad = B("OnPitRoad") ?? false,
            InGarage = B("IsInGarage") ?? false,
            Flags = (uint)(I("SessionFlags") ?? 0),
            PitSvcFlags = I("PitSvFlags"),
            PitSvcFuelLiters = F("PitSvFuel"),
            FastRepairAvailable = I("FastRepairAvailable"),
            TireCompound = I("PlayerTireCompound"),
            EngineWarnings = I("EngineWarnings"),
            TrackLengthKm = IRacingSdkSource.ParseTrackLengthKm(_session?.WeekendInfo?.TrackLength),
            SectorStartPcts = _sectorStarts,
        };
    }

    // --- leitura tipada dos quadros (1 byte=char, 2=int32, 3=uint32, 4=float, 5=double) ---

    private double? F(string name)
    {
        if (!_vars.TryGetValue(name, out var v)) return null;
        return v.Type switch
        {
            4 => BitConverter.ToSingle(_row, v.Offset),
            5 => BitConverter.ToDouble(_row, v.Offset),
            2 => BitConverter.ToInt32(_row, v.Offset),
            _ => null,
        };
    }

    private int? I(string name)
    {
        if (!_vars.TryGetValue(name, out var v)) return null;
        return v.Type switch
        {
            2 => BitConverter.ToInt32(_row, v.Offset),
            3 => unchecked((int)BitConverter.ToUInt32(_row, v.Offset)),
            4 => (int)BitConverter.ToSingle(_row, v.Offset),
            _ => null,
        };
    }

    private bool? B(string name)
    {
        if (!_vars.TryGetValue(name, out var v)) return null;
        return v.Type switch
        {
            1 => _row[v.Offset] != 0,
            2 => BitConverter.ToInt32(_row, v.Offset) != 0,
            _ => null,
        };
    }

    public void Dispose()
    {
        _view.Dispose();
        _map.Dispose();
    }
}
