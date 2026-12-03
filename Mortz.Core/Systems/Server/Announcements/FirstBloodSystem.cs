using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Events;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Systems.Server.Scoring;
using Death = Mortz.Core.Components.Death;

namespace Mortz.Core.Systems.Server.Announcements;

[System(Stage.RULES, typeof(ScoringSystem))]
internal sealed class FirstBloodSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return;
        foreach ((Entity death, Death _, DeathCause cause) in stage.World.Query<Death, DeathCause>())
        {
            if (match.Has<FirstBloodTaken>())
                return;
            if (cause.Kind != DeathKind.KILL)
                continue;
            match.Set(new FirstBloodTaken());
            Entity happening = stage.World.Spawn();
            happening.Set(new Transient());
            happening.Set(new GameEvent(GameEventKind.FIRST_BLOOD, 0, 0));
            happening.Relate<Actor>(death.GetTarget<Actor>());
            happening.Relate<Victim>(death.GetTarget<Victim>());
        }
    }
}
