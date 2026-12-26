using iRacingAssist.Core.Coaching;

namespace iRacingAssist.History;

/// <summary>Preferencias do coach guardadas no SQLite (tabela coach_preferences), por pista.</summary>
public sealed class CoachPreferencesStore : ICoachPreferences
{
    private readonly LapHistoryStore _store;

    public CoachPreferencesStore(LapHistoryStore store)
    {
        _store = store;
    }

    public IReadOnlySet<int> MutedCorners(string track) => _store.LoadMutedCorners(track);

    public void SetMuted(string track, int corner, bool muted) => _store.SetCornerMuted(track, corner, muted);
}
