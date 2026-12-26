using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Race;

/// <summary>Um carro na sessão, como a telemetria publica (todos os carros, via CarIdx*).</summary>
public sealed record FieldCar(
    int CarIdx,
    int Position,
    int ClassPosition,
    int ClassId,
    string Name,
    string Number,
    double LapDistPct,
    int TrackSurface,
    bool OnPitRoad,
    bool IsPlayer);

/// <summary>Carro à frente ou atrás do piloto, com distância em metros e gap em segundos.</summary>
public sealed record NeighborCar(FieldCar Car, double DistanceMeters, double? GapSeconds);

/// <summary>O "campo" da corrida derivado da telemetria: frente, trás, líder, líder da classe.</summary>
public sealed record RaceField
{
    public bool Available { get; init; }
    public int PlayerCarIdx { get; init; }
    public double TrackLengthMeters { get; init; }
    public double PlayerLapDistPct { get; init; }
    public NeighborCar? CarAhead { get; init; }
    public NeighborCar? CarBehind { get; init; }
    public FieldCar? Leader { get; init; }
    public FieldCar? ClassLeader { get; init; }
    public double? GapToLeaderSeconds { get; init; }
    public double? GapToClassLeaderSeconds { get; init; }
    public IReadOnlyList<FieldCar> Cars { get; init; } = Array.Empty<FieldCar>();
}

/// <summary>
/// Monta o RaceField a partir dos arrays CarIdx* do SDK. Tudo deterministico: distância =
/// diferenca de LapDistPct (com volta) x comprimento da pista; gap em segundos vem de
/// CarIdxF2Time (tempo atras do lider) e, se nao houver, e estimado por distancia/velocidade.
/// </summary>
public static class RaceFieldBuilder
{
    public static RaceField Build(TelemetrySnapshot s)
    {
        if (s.CarIdxLapDistPct is not { Length: > 0 } pct || s.TrackLengthKm is not > 0.1) return new RaceField();
        var trackMeters = s.TrackLengthKm.Value * 1000.0;
        var playerIdx = s.PlayerCarIdx ?? -1;

        int IntAt(int[]? a, int i) => a is not null && i >= 0 && i < a.Length ? a[i] : 0;
        bool BoolAt(bool[]? a, int i) => a is not null && i >= 0 && i < a.Length && a[i];
        string TextAt(string[]? a, int i, string fallback) =>
            a is not null && i >= 0 && i < a.Length && a[i].Length > 0 ? a[i] : fallback;

        var cars = new List<FieldCar>();
        for (var i = 0; i < pct.Length; i++)
        {
            var surface = s.CarIdxTrackSurface is { } ts && i < ts.Length ? ts[i] : -1;
            if (surface < 0) continue;                       // carro fora do mundo
            var d = pct[i];
            if (d is < 0 or > 1.0) continue;
            var position = IntAt(s.CarIdxPosition, i);
            var isPlayer = i == playerIdx;
            if (position <= 0 && !isPlayer) continue;        // ainda sem posição (grid/entrada)
            cars.Add(new FieldCar(
                i,
                position,
                IntAt(s.CarIdxClassPosition, i),
                IntAt(s.CarIdxClassId, i),
                TextAt(s.CarIdxDriverName, i, "Carro"),
                TextAt(s.CarIdxCarNumber, i, i.ToString()),
                d,
                surface,
                BoolAt(s.CarIdxOnPitRoad, i),
                isPlayer));
        }

        var player = cars.FirstOrDefault(c => c.IsPlayer);
        if (player is null) return new RaceField();

        var playerPct = player.LapDistPct;
        var onTrack = cars.Where(c => !c.OnPitRoad && c.TrackSurface is 0 or 3 && !c.IsPlayer).ToList();

        double AheadPct(double other)
        {
            var d = other - playerPct;
            if (d <= 0) d += 1;
            return d;
        }

        double BehindPct(double other)
        {
            var d = playerPct - other;
            if (d <= 0) d += 1;
            return d;
        }

        double? Gap(FieldCar other, double meters)
        {
            if (s.CarIdxF2Time is { } f2 && playerIdx >= 0 && playerIdx < f2.Length && other.CarIdx < f2.Length &&
                f2[playerIdx] > 0 && f2[other.CarIdx] > 0)
            {
                return Math.Abs(f2[other.CarIdx] - f2[playerIdx]);
            }

            var speedMs = s.SpeedKmh is > 5 ? s.SpeedKmh.Value / 3.6 : 0;
            return speedMs > 5 ? meters / speedMs : null;
        }

        NeighborCar? Nearest(List<FieldCar> pool, bool ahead)
        {
            FieldCar? best = null;
            var bestMeters = double.MaxValue;
            foreach (var c in pool)
            {
                var meters = (ahead ? AheadPct(c.LapDistPct) : BehindPct(c.LapDistPct)) * trackMeters;
                if (meters < 1.0 || meters >= bestMeters) continue;
                bestMeters = meters;
                best = c;
            }

            return best is null ? null : new NeighborCar(best, bestMeters, Gap(best, bestMeters));
        }

        var sameClass = player.ClassId > 0 ? onTrack.Where(c => c.ClassId == player.ClassId).ToList() : onTrack;
        var leader = cars.Where(c => c.Position > 0).OrderBy(c => c.Position).FirstOrDefault();
        var classLeader = sameClass.Where(c => c.ClassPosition > 0).OrderBy(c => c.ClassPosition).FirstOrDefault()
                          ?? (classLeaderOfPlayer(cars, player, playerIdx) ?? leader);

        double? gapLeader = null;
        double? gapClassLeader = null;
        if (leader is not null)
        {
            gapLeader = leader.IsPlayer ? 0 : Gap(leader, AheadPct(leader.LapDistPct) * trackMeters);
        }

        if (classLeader is not null && !classLeader.IsPlayer)
        {
            gapClassLeader = classLeader.ClassId == player.ClassId
                ? Gap(classLeader, AheadPct(classLeader.LapDistPct) * trackMeters)
                : null;
        }
        else if (classLeader is not null && classLeader.IsPlayer)
        {
            gapClassLeader = 0;
        }

        return new RaceField
        {
            Available = true,
            PlayerCarIdx = playerIdx,
            TrackLengthMeters = trackMeters,
            PlayerLapDistPct = playerPct,
            CarAhead = Nearest(sameClass, ahead: true),
            CarBehind = Nearest(sameClass, ahead: false),
            Leader = leader,
            ClassLeader = classLeader,
            GapToLeaderSeconds = gapLeader,
            GapToClassLeaderSeconds = gapClassLeader,
            Cars = cars,
        };
    }

    private static FieldCar? classLeaderOfPlayer(List<FieldCar> cars, FieldCar player, int playerIdx)
    {
        // se o piloto tem posicao de classe valida e e o primeiro da classe, ele e o lider da classe
        return cars.Where(c => c.ClassId == player.ClassId && c.ClassPosition > 0)
            .OrderBy(c => c.ClassPosition)
            .FirstOrDefault();
    }
}
