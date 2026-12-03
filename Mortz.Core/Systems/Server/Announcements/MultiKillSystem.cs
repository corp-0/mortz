using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Events;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Server.Scoring;

namespace Mortz.Core.Systems.Server.Announcements;

[System(Stage.RULES, typeof(ScoringSystem))]
internal sealed class MultiKillSystem : ISystem
{
    public const int WINDOW_TICKS = 3 * SimConfig.TICK_RATE;

    public void Run(StageContext stage)
    {
        List<(Entity Killer, int Chain)> peaks = [];
        foreach ((Entity death, DeathCause cause) in stage.World.Query<DeathCause>())
        {
            if (cause.Kind != DeathKind.KILL)
                continue;
            Entity killer = death.GetTarget<Actor>();
            if (killer.Body is not { } killerBody)
                continue;
            int chain = CountChain(stage, killerBody);
            if (chain > 1)
                RaisePeak(peaks, killer, chain);
        }

        foreach ((Entity killer, int chain) in peaks)
        {
            Entity happening = stage.World.Spawn();
            happening.Set(new Transient());
            happening.Set(new GameEvent(GameEventKind.MULTI_KILL, (byte)Math.Min(chain, byte.MaxValue), 0));
            happening.Relate<Actor>(killer);
        }
    }

    private static int CountChain(StageContext stage, Entity body)
    {
        int chain = 1;
        if (body.TryGet(out KillChain run) && stage.Tick - run.Tick <= WINDOW_TICKS)
            chain = run.Count + 1;
        body.Set(new KillChain(chain, stage.Tick));
        return chain;
    }

    private static void RaisePeak(List<(Entity Killer, int Chain)> peaks, Entity killer, int chain)
    {
        for (int i = 0; i < peaks.Count; i++)
        {
            if (peaks[i].Killer != killer)
                continue;
            peaks[i] = (killer, chain);
            return;
        }

        peaks.Add((killer, chain));
    }
}
