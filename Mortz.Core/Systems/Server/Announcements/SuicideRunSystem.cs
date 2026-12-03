using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Events;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Server.Scoring;

namespace Mortz.Core.Systems.Server.Announcements;

[System(Stage.RULES, typeof(ScoringSystem))]
internal sealed class SuicideRunSystem : ISystem
{
    public const int WINDOW_TICKS = 30 * SimConfig.TICK_RATE;

    public void Run(StageContext stage)
    {
        foreach ((Entity death, DeathCause cause) in stage.World.Query<DeathCause>())
        {
            Entity victim = death.GetTarget<Victim>();
            if (cause.Kind == DeathKind.KILL)
            {
                Entity killer = death.GetTarget<Actor>();
                if (killer.Body is { } killerBody)
                    killerBody.RemoveIfPresent<SuicideRun>();
            }

            if (cause.Kind is not (DeathKind.FALL or DeathKind.SUICIDE))
                continue;
            if (victim.Body is not { } victimBody)
                continue;
            int count = CountRun(stage, victimBody);
            SuicideCause suicideCause = SuicideCause.BLAST;
            if (cause.Kind == DeathKind.FALL)
                suicideCause = SuicideCause.FALL;
            Entity happening = stage.World.Spawn();
            happening.Set(new Transient());
            happening.Set(new GameEvent(GameEventKind.SUICIDE, (byte)Math.Min(count, byte.MaxValue), (byte)suicideCause));
            happening.Relate<Actor>(victim);
        }
    }

    private static int CountRun(StageContext stage, Entity body)
    {
        int count = 1;
        if (body.TryGet(out SuicideRun run) && stage.Tick - run.Tick <= WINDOW_TICKS)
            count = run.Count + 1;
        body.Set(new SuicideRun(count, stage.Tick));
        return count;
    }
}
