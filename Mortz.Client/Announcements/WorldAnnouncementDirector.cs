using Mortz.Client.Session;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Teams;

namespace Mortz.Client.Announcements;

public sealed class WorldAnnouncementDirector : IAnnouncementDirector, IDisposable
{
    private readonly ClientSession _session;

    public WorldAnnouncementDirector(ClientSession session)
    {
        _session = session;
        _session.WorldChanged += OnWorldChanged;
        MatchPoint = ReadMatchPoint();
    }

    public event Action<IReadOnlyList<Announcement>>? BatchReady;

    public event Action<MatchPointState?>? MatchPointChanged;

    public MatchPointState? MatchPoint { get; private set; }

    public void Dispose() => _session.WorldChanged -= OnWorldChanged;

    private void OnWorldChanged(Dirty changed)
    {
        List<JudgedEvent> events = [];
        foreach (EntityId id in changed.Spawns)
        {
            Entity entity = _session.World[id];
            if (entity.Find<GameEvent>() is not { } judged)
                continue;
            int actor = entity.FindTarget<Actor>()?.Id.Value ?? 0;
            int victim = entity.FindTarget<Victim>()?.Id.Value ?? 0;
            events.Add(new JudgedEvent(judged.Kind, actor, victim, judged.Magnitude, judged.Detail));
        }

        if (events.Count > 0)
            BatchReady?.Invoke(AnnouncementBatches.Describe(events, NameOf, TeamOf));
        MatchPointState? matchPoint = ReadMatchPoint();
        if (matchPoint == MatchPoint)
            return;
        MatchPoint = matchPoint;
        MatchPointChanged?.Invoke(matchPoint);
    }

    private MatchPointState? ReadMatchPoint()
    {
        if (_session.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return null;
        if (match.Find<OnMatchPoint>() is not { } held)
            return null;
        MatchPointLeader? leader = null;
        if (match.FindTarget<Leader>() is { } led)
        {
            leader = led.TryGet(out TeamSide side)
                ? new MatchPointLeader(Teams.Name(side.Value), side.Value)
                : new MatchPointLeader(NameOf(led.Id.Value), TeamOf(led.Id.Value));
        }

        return new MatchPointState(held.Remaining, leader);
    }

    private string NameOf(int player) =>
        _session.World[new EntityId(player)].Find<PlayerName>()?.Value ?? "Unknown";

    private Team? TeamOf(int player)
    {
        Entity entity = _session.World[new EntityId(player)];
        if (!entity.Exists)
            return null;
        return entity.FindTarget<Squad>()?.Find<TeamSide>()?.Value;
    }
}
