using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Events;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Server.Scoring;

namespace Mortz.Core.Systems.Server.Announcements;

[System(Stage.RULES, typeof(ScoringSystem))]
internal sealed class TeamWipeSystem : ISystem
{
    public const int WINDOW_TICKS = 15 * SimConfig.TICK_RATE;

    public void Run(StageContext stage)
    {
        foreach ((Entity death, DeathCause cause) in stage.World.Query<DeathCause>())
        {
            Entity victim = death.GetTarget<Victim>();
            if (victim.Body is { } victimBody)
                ClearRun(victimBody);
            if (cause.Kind != DeathKind.KILL)
                continue;
            Entity killer = death.GetTarget<Actor>();
            if (killer.Body is not { } killerBody)
                continue;
            if (!IsWipe(stage, killer, killerBody, victim))
                continue;
            Entity happening = stage.World.Spawn();
            happening.Set(new Transient());
            happening.Set(new GameEvent(GameEventKind.TEAM_WIPE, 0, 0));
            happening.Relate<Actor>(killer);
        }
    }

    private static bool IsWipe(StageContext stage, Entity killer, Entity killerBody, Entity victim)
    {
        if (killer.FindTarget<Squad>() is not { } killerTeam || victim.FindTarget<Squad>() is not { } victimTeam)
            return false;
        if (killerTeam == victimTeam)
            return false;
        if (stage.Tick - (killerBody.Find<WipeRun>()?.Tick ?? 0) > WINDOW_TICKS)
            ClearRun(killerBody);
        killerBody.Relate<Casualty>(victim);
        killerBody.Set(new WipeRun(stage.Tick));
        foreach ((Entity team, TeamSide _) in stage.World.Query<TeamSide>())
        {
            if (team == killerTeam)
                continue;
            foreach (Entity member in team.TargetedBy<Squad>())
            {
                if (member.Body is not null && !killerBody.Relates<Casualty>(member))
                    return false;
            }
        }

        ClearRun(killerBody);
        return true;
    }

    private static void ClearRun(Entity body)
    {
        foreach (Entity wiped in body.Targets<Casualty>())
        {
            body.Unrelate<Casualty>(wiped);
        }
    }
}
