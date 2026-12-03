using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Scoring;

[System(Stage.RULES, typeof(ScoringSystem))]
internal sealed class VictorySystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _) || match.FindTarget<Winner>() is not { } winner)
            return;
        int lap = match.Get<VictoryLapLength>().Ticks;
        match.Set(new MatchPhase(MatchPhaseKind.VICTORY_LAP));
        match.Set(new LobbyTimer(stage.Tick + lap));
        CreditWinners(winner);
        if (match.FindTargetedBy<FinalBlow>() is not { } death)
            return;
        death.Remove<Transient>();
        if (death.FindTarget<Source>() is { } blast)
            blast.RemoveIfPresent<Transient>();
    }

    private static void CreditWinners(Entity winner)
    {
        if (!winner.Has<TeamSide>())
        {
            winner.Set(new Wins((winner.Find<Wins>()?.Count ?? 0) + 1));
            return;
        }

        foreach (Entity member in winner.TargetedBy<Squad>())
        {
            if (member.Body is not null)
                member.Set(new Wins((member.Find<Wins>()?.Count ?? 0) + 1));
        }
    }
}
