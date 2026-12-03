using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Teams;

namespace Mortz.Core.Match.Objectives;

public static class DeadlockReadout
{
    public static DeadlockObjectiveState? Read(World world)
    {
        if (world.FindSingle<MatchPhase>() is not (Entity match, _))
            return null;
        if (match.Get<ModeRulesSetting>().Value.Objective is not DeadlockObjectiveRulesSnapshot rules)
            return null;
        Entity? blue = null;
        Entity? red = null;
        foreach ((Entity team, TeamSide side) in world.Query<TeamSide>())
        {
            if (side.Value == Team.BLUE)
                blue = team;
            if (side.Value == Team.RED)
                red = team;
        }

        if (blue is not { } blueTeam || red is not { } redTeam)
            return null;
        Team? capture = null;
        if (match.FindTarget<Winner>() is { } winner && winner.TryGet(out TeamSide won))
            capture = won.Value;
        return new DeadlockObjectiveState(DeadlockObjective.CAPACITY,
            blueTeam.Find<CaptureProgress>()?.Value ?? 0, redTeam.Find<CaptureProgress>()?.Value ?? 0,
            blueTeam.Has<Occupying>(), redTeam.Has<Occupying>(),
            CountGrace(blueTeam, rules), CountGrace(redTeam, rules),
            blueTeam.Has<Decaying>(), redTeam.Has<Decaying>(), capture);
    }

    private static int CountGrace(Entity team, DeadlockObjectiveRulesSnapshot rules)
    {
        if (team.Has<Occupying>())
            return rules.AbsenceDelayTicks;
        return Math.Max(0, rules.AbsenceDelayTicks - (team.Find<Absence>()?.Ticks ?? 0));
    }
}
