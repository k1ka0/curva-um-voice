using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Telemetry;

/// <summary>Fonte de leituras: SDK ao vivo ou simulador de desenvolvimento.</summary>
public interface ITelemetrySource
{
    SourceMode Mode { get; }
    TelemetrySnapshot Read();
}
