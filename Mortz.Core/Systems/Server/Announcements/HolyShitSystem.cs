using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Events;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Systems.Server.Scoring;

namespace Mortz.Core.Systems.Server.Announcements;

[System(Stage.RULES, typeof(ScoringSystem))]
internal sealed class HolyShitSystem : ISystem
{
    public const int KILLS = 3;

    public void Run(StageContext stage)
    {
        List<(Entity Killer, Entity Blast, int Kills)> counts = [];
        foreach ((Entity death, DeathCause cause) in stage.World.Query<DeathCause>())
        {
            if (cause.Kind != DeathKind.KILL || death.FindTarget<Source>() is not { } blast)
                continue;
            Entity killer = death.GetTarget<Actor>();
            if (killer.Body is not null)
                Count(counts, killer, blast);
        }

        foreach ((Entity killer, Entity _, int kills) in counts)
        {
            if (kills < KILLS)
                continue;
            Entity happening = stage.World.Spawn();
            happening.Set(new Transient());
            happening.Set(new GameEvent(GameEventKind.HOLY_SHIT, (byte)Math.Min(kills, byte.MaxValue), 0));
            happening.Relate<Actor>(killer);
        }
    }

    private static void Count(List<(Entity Killer, Entity Blast, int Kills)> counts, Entity killer, Entity blast)
    {
        for (int i = 0; i < counts.Count; i++)
        {
            if (counts[i].Killer != killer || counts[i].Blast != blast)
                continue;
            counts[i] = (killer, blast, counts[i].Kills + 1);
            return;
        }

        counts.Add((killer, blast, 1));
    }
}
