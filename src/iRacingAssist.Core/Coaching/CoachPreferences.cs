namespace iRacingAssist.Core.Coaching;

/// <summary>Preferencias do coach por pista: curvas que o piloto pediu para nao corrigir ("essa curva e meu jeito").</summary>
public interface ICoachPreferences
{
    IReadOnlySet<int> MutedCorners(string track);
    void SetMuted(string track, int corner, bool muted);
}

/// <summary>Fallback em memoria (historico desligado ou testes).</summary>
public sealed class InMemoryCoachPreferences : ICoachPreferences
{
    private readonly Dictionary<string, SortedSet<int>> _muted = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlySet<int> MutedCorners(string track) =>
        _muted.TryGetValue(track ?? "", out var set) ? new HashSet<int>(set) : new HashSet<int>();

    public void SetMuted(string track, int corner, bool muted)
    {
        var key = track ?? "";
        if (!_muted.TryGetValue(key, out var set))
        {
            set = new SortedSet<int>();
            _muted[key] = set;
        }

        if (muted) set.Add(corner);
        else set.Remove(corner);
    }
}
