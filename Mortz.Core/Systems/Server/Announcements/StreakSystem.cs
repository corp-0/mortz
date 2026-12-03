using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Events;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Systems.Server.Scoring;

namespace Mortz.Core.Systems.Server.Announcements;

[System(Stage.RULES, typeof(ScoringSystem))]
internal sealed class StreakSystem : ISystem
{
    public const int SHUTDOWN_STREAK = 5;

    public void Run(StageContext stage)
    {
        foreach ((Entity death, DeathCause cause) in stage.World.Query<DeathCause>())
        {
            Entity victim = death.GetTarget<Victim>();
            int victimStreak = 0;
            if (victim.Body is { } victimBody)
            {
                victimStreak = victimBody.Find<Streak>()?.Count ?? 0;
                victimBody.Set(new Streak(0));
            }

            if (cause.Kind != DeathKind.KILL)
                continue;
            Entity killer = death.GetTarget<Actor>();
            if (killer.Body is not { } killerBody)
                continue;
            if (victimStreak >= SHUTDOWN_STREAK)
                Announce(stage.World, GameEventKind.SHUTDOWN, killer, victim, victimStreak);
            int streak = (killerBody.Find<Streak>()?.Count ?? 0) + 1;
            killerBody.Set(new Streak(streak));
            if (Streaks.AnnouncementOrdinal(streak) >= 0)
                Announce(stage.World, GameEventKind.KILL_STREAK, killer, null, streak);
        }
    }

    private static void Announce(World world, GameEventKind kind, Entity killer, Entity? victim, int streak)
    {
        Entity happening = world.Spawn();
        happening.Set(new Transient());
        happening.Set(new GameEvent(kind, (byte)Math.Min(streak, byte.MaxValue), 0));
        happening.Relate<Actor>(killer);
        if (victim is { } killed)
            happening.Relate<Victim>(killed);
    }
}
