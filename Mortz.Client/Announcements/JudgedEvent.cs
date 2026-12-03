using Mortz.Core.Match.Events;
using Mortz.Core.Match.Teams;

namespace Mortz.Client.Announcements;

public readonly record struct JudgedEvent(GameEventKind Kind, int ActorId, int VictimId, byte Magnitude, byte Detail);

public static class AnnouncementBatches
{
    public static Announcement[] Describe(
        IReadOnlyList<JudgedEvent> events, Func<int, string> name, Func<int, Team?> team) =>
        DropCoveredRegularKills(FoldHolyShit(events))
            .OrderBy(e => Priority(e.Kind))
            .Select(e => new Announcement(
                e.Kind,
                new Combatant(e.ActorId, name(e.ActorId), team(e.ActorId)),
                new Combatant(e.VictimId, name(e.VictimId), team(e.VictimId)),
                e.Magnitude,
                (SuicideCause)e.Detail))
            .ToArray();

    private static IReadOnlyList<JudgedEvent> DropCoveredRegularKills(IReadOnlyList<JudgedEvent> batch)
    {
        HashSet<int> actorsWithSpecials = batch
            .Where(e => ReplacesRegularKill(e.Kind))
            .Select(e => e.ActorId)
            .ToHashSet();
        if (actorsWithSpecials.Count == 0)
            return batch;
        return batch
            .Where(e => e.Kind != GameEventKind.REGULAR_KILL || !actorsWithSpecials.Contains(e.ActorId))
            .ToArray();
    }

    private static IReadOnlyList<JudgedEvent> FoldHolyShit(IReadOnlyList<JudgedEvent> batch)
    {
        if (batch.All(e => e.Kind != GameEventKind.HOLY_SHIT))
            return batch;
        List<JudgedEvent> folded = new(batch.Count);
        foreach (JudgedEvent e in batch)
        {
            switch (e.Kind)
            {
                case GameEventKind.HOLY_SHIT:
                    byte chain = batch
                        .Where(other => other.Kind == GameEventKind.MULTI_KILL && other.ActorId == e.ActorId)
                        .Select(other => other.Magnitude)
                        .DefaultIfEmpty(e.Magnitude)
                        .Max();
                    folded.Add(e with { Magnitude = Math.Max(chain, e.Magnitude) });
                    break;
                case GameEventKind.MULTI_KILL when batch.Any(other =>
                    other.Kind == GameEventKind.HOLY_SHIT && other.ActorId == e.ActorId):
                    break;
                default:
                    folded.Add(e);
                    break;
            }
        }

        return folded;
    }

    private static int Priority(GameEventKind kind) => kind switch
    {
        GameEventKind.HOLY_SHIT => 0,
        GameEventKind.FIRST_BLOOD => 1,
        GameEventKind.TEAM_WIPE => 2,
        GameEventKind.SHUTDOWN => 3,
        GameEventKind.MULTI_KILL => 4,
        GameEventKind.KILL_STREAK => 5,
        GameEventKind.REVENGE => 6,
        GameEventKind.SUICIDE => 7,
        GameEventKind.HUMILIATION => 8,
        GameEventKind.REGULAR_KILL or GameEventKind.TEAM_KILL => 9,
        _ => 10,
    };

    private static bool ReplacesRegularKill(GameEventKind kind) => kind is
        GameEventKind.FIRST_BLOOD or
        GameEventKind.HUMILIATION or
        GameEventKind.SHUTDOWN or
        GameEventKind.HOLY_SHIT or
        GameEventKind.MULTI_KILL or
        GameEventKind.KILL_STREAK or
        GameEventKind.REVENGE or
        GameEventKind.TEAM_WIPE;
}
