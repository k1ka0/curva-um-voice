using YamlDotNet.Serialization;

namespace iRacingAssist.Telemetry;

/// <summary>Trechos do SessionInfo (YAML) usados pelo MVP.</summary>
public sealed class SessionYaml
{
    public WeekendYaml? WeekendInfo { get; set; }
    public SessionInfoYaml? SessionInfo { get; set; }
    public DriverInfoYaml? DriverInfo { get; set; }
    public SplitTimeYaml? SplitTimeInfo { get; set; }

    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .IgnoreUnmatchedProperties()
        .Build();

    public static SessionYaml? Parse(string? yaml)
    {
        if (string.IsNullOrWhiteSpace(yaml)) return null;
        try
        {
            return Deserializer.Deserialize<SessionYaml>(yaml);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public sealed class WeekendYaml
    {
        public string? TrackName { get; set; }
        public string? TrackDisplayName { get; set; }
        public string? TrackLength { get; set; }
        public string? TrackConfigName { get; set; }
        public WeekendOptionsYaml? WeekendOptions { get; set; }
    }

    public sealed class WeekendOptionsYaml
    {
        /// <summary>Numero ou "unlimited" (ver ParseIncidentLimit no IRacingSdkSource).</summary>
        public string? IncidentLimit { get; set; }
        public string? IncidentWarningInitialLimit { get; set; }
        public string? IncidentWarningSubsequentLimit { get; set; }
    }

    public sealed class SessionInfoYaml
    {
        public int? CurrentSessionNum { get; set; }
        public List<SessionEntry>? Sessions { get; set; }
    }

    public sealed class SessionEntry
    {
        public int SessionNum { get; set; }
        public string? SessionType { get; set; }
        public string? SessionLaps { get; set; }
        public string? SessionTime { get; set; }
    }

    public sealed class DriverInfoYaml
    {
        public int? DriverCarIdx { get; set; }
        public double? DriverCarFuelMaxLtr { get; set; }
        public List<DriverEntry>? Drivers { get; set; }
    }

    public sealed class SplitTimeYaml
    {
        public List<SectorEntry>? Sectors { get; set; }
    }

    public sealed class SectorEntry
    {
        public int SectorNum { get; set; }
        public double SectorStartPct { get; set; }
    }

    public sealed class DriverEntry
    {
        public int CarIdx { get; set; }
        public string? CarScreenName { get; set; }
        public string? CarNumber { get; set; }
        public string? UserName { get; set; }
        public int? CarClassID { get; set; }
    }
}
