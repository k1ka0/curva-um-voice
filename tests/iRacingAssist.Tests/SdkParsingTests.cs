using iRacingAssist.Core.Telemetry;
using iRacingAssist.Telemetry;

namespace iRacingAssist.Tests;

public class SdkParsingTests
{
    private const string SampleYaml = """
WeekendInfo:
 TrackName: interlagos
 TrackID: 25
 TrackLength: 4.31 km
 TrackDisplayName: Autódromo José Carlos Pace
 TrackConfigName: Grand Prix
DriverInfo:
 DriverCarIdx: 0
 DriverCarFuelMaxLtr: 46.0
 Drivers:
 - CarIdx: 0
   CarNumber: "1"
   CarScreenName: Ferrari 488 GT3 Evo 2020
   UserName: Teste
SessionInfo:
 CurrentSessionNum: 0
 Sessions:
 - SessionNum: 0
   SessionLaps: 12
   SessionTime: 1800 sec
   SessionType: Race
 - SessionNum: 1
   SessionLaps: unlimited
   SessionTime: unlimited
   SessionType: Lone Qualify
""";

    [Fact]
    public void SessionYaml_LendoOsCamposDoMvp()
    {
        var parsed = SessionYaml.Parse(SampleYaml);

        Assert.NotNull(parsed);
        Assert.Equal("Autódromo José Carlos Pace", parsed!.WeekendInfo!.TrackDisplayName);
        Assert.Equal("4.31 km", parsed.WeekendInfo.TrackLength);
        Assert.Equal(0, parsed.SessionInfo!.CurrentSessionNum);
        Assert.Equal(2, parsed.SessionInfo.Sessions!.Count);
        Assert.Equal("Race", parsed.SessionInfo.Sessions[0].SessionType);
        Assert.Equal("12", parsed.SessionInfo.Sessions[0].SessionLaps);
        Assert.Equal("Ferrari 488 GT3 Evo 2020", parsed.DriverInfo!.Drivers![0].CarScreenName);
        Assert.Equal(46.0, parsed.DriverInfo.DriverCarFuelMaxLtr);
    }

    [Fact]
    public void SessionYaml_LixoNaoQuebra()
    {
        Assert.Null(SessionYaml.Parse("::: não é yaml :::"));
        Assert.Null(SessionYaml.Parse(""));
        Assert.Null(SessionYaml.Parse(null));
    }

    [Theory]
    [InlineData("12", 12)]
    [InlineData("12 laps", 12)]
    [InlineData("unlimited", null)]
    [InlineData("", null)]
    public void ParseLaps(string value, int? expected)
    {
        Assert.Equal(expected, IRacingSdkSource.ParseLaps(value));
    }

    [Theory]
    [InlineData("4.31 km", 4.31)]
    [InlineData("4,31 km", 4.31)]
    [InlineData("", null)]
    public void ParseTrackLength(string value, double? expected)
    {
        var km = IRacingSdkSource.ParseTrackLengthKm(value);
        Assert.Equal(expected, km is null ? null : Math.Round(km.Value, 2));
    }

    [Theory]
    [InlineData("Race", SessionKind.Race)]
    [InlineData("Lone Qualify", SessionKind.Qualify)]
    [InlineData("Open Practice", SessionKind.Practice)]
    [InlineData("Warmup", SessionKind.Warmup)]
    [InlineData("Test", SessionKind.Test)]
    [InlineData("", SessionKind.Unknown)]
    public void ParseSessionKind(string value, SessionKind expected)
    {
        Assert.Equal(expected, IRacingSdkSource.ParseSessionKind(value));
    }

    [Fact]
    public void LeituraSemSimulador_NaoLancaExcecao()
    {
        using var source = new IRacingSdkSource();
        var snapshot = source.Read();

        Assert.NotNull(snapshot);
        Assert.True(snapshot.Mode is SourceMode.Disconnected or SourceMode.IRacing);
    }
}
