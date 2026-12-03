using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Events;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Systems.Server.Scoring;

namespace Mortz.Core.Systems.Server.Announcements;

[System(Stage.RULES, typeof(ScoringSystem))]
internal sealed class GrudgeSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity death, DeathCause cause) in stage.World.Query<DeathCause>())
        {
            if (cause.Kind != DeathKind.KILL)
                continue;
            Entity killer = death.GetTarget<Actor>();
            if (killer.Body is not { } killerBody)
                continue;
            Entity victim = death.GetTarget<Victim>();
            if (killerBody.Relates<Nemesis>(victim))
            {
                killerBody.Unrelate<Nemesis>(victim);
                Entity happening = stage.World.Spawn();
                happening.Set(new Transient());
                happening.Set(new GameEvent(GameEventKind.REVENGE, 0, 0));
                happening.Relate<Actor>(killer);
                happening.Relate<Victim>(victim);
            }

            if (victim.Body is not { } victimBody)
                continue;
            foreach (Entity previous in victimBody.Targets<Nemesis>())
            {
                victimBody.Unrelate<Nemesis>(previous);
            }

            victimBody.Relate<Nemesis>(killer);
        }
    }
}
