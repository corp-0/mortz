using Mortz.Client.Announcements;
using Mortz.Core.Match.Teams;

namespace Mortz.Client.Debug;

public sealed class FakeAnnouncementDirector : IAnnouncementDirector
{
    public event Action<IReadOnlyList<Announcement>>? BatchReady;
    public event Action<MatchPointState?>? MatchPointChanged;

    public MatchPointState? MatchPoint { get; private set; }

    public void Fire(params JudgedEvent[] events) =>
        BatchReady?.Invoke(AnnouncementBatches.Describe(events, DebugName, DebugTeam));

    public void SetMatchPoint(MatchPointState? state)
    {
        MatchPoint = state;
        MatchPointChanged?.Invoke(MatchPoint);
    }

    public static string DebugName(int id) => $"Player {id}";

    /// <summary>Nobody has a side in the debug scene.</summary>
    private static Team? DebugTeam(int id) => null;
}
