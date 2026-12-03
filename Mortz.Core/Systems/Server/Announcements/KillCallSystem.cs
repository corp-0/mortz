using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Events;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Systems.Server.Scoring;

namespace Mortz.Core.Systems.Server.Announcements;

[System(Stage.RULES, typeof(ScoringSystem))]
internal sealed class KillCallSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity death, DeathCause cause) in stage.World.Query<DeathCause>())
        {
            if (death.FindTarget<Actor>() is not { } killer)
                continue;
            Entity victim = death.GetTarget<Victim>();
            if (cause.Kind == DeathKind.TEAM_KILL)
                Announce(stage.World, GameEventKind.TEAM_KILL, killer, victim);
            if (cause.Kind != DeathKind.KILL || killer.Body is null)
                continue;
            Announce(stage.World, GameEventKind.REGULAR_KILL, killer, victim);
            if (death.Has<OwnGoal>())
                Announce(stage.World, GameEventKind.HUMILIATION, killer, victim);
        }
    }

    private static void Announce(World world, GameEventKind kind, Entity killer, Entity victim)
    {
        Entity happening = world.Spawn();
        happening.Set(new Transient());
        happening.Set(new GameEvent(kind, 0, 0));
        happening.Relate<Actor>(killer);
        happening.Relate<Victim>(victim);
    }
}
