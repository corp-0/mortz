using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Server.Scoring;
using Death = Mortz.Core.Components.Death;

namespace Mortz.Core.Systems.Server.Match;

[System(Stage.RULES, typeof(ScoringSystem))]
internal sealed class ParticipationSystem : ISystem
{
    public const int DEATH_VIEW_TICKS = SimConfig.TICK_RATE * 2;
    public const int MIN_SPECTATE_RETURN_TICKS = SimConfig.TICK_RATE * 3;

    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return;
        bool isSpectating = match.Get<ModeRulesSetting>().Value.SpectateDuringRespawn;
        foreach ((Entity death, Death _) in stage.World.Query<Death>())
        {
            Entity victim = death.GetTarget<Victim>();
            if (victim.Body is not { } body)
                continue;
            body.RemoveIfPresent<Spectating>();
            if (isSpectating)
                body.Set(new DeathView(stage.Tick + DEATH_VIEW_TICKS));
            else
                body.RemoveIfPresent<DeathView>();
        }

        foreach ((Entity body, DeathView view) in stage.World.Query<DeathView>())
        {
            if (!body.Has<Dead>())
            {
                body.Remove<DeathView>();
                continue;
            }

            if (view.Until > stage.Tick)
                continue;
            if (!IsReturnFarOff(stage, body))
                continue;
            body.Remove<DeathView>();
            body.Set(new Spectating());
        }

        foreach ((Entity body, Spectating _) in stage.World.QueryWithout<Dead, Spectating>())
        {
            body.Remove<Spectating>();
        }
    }

    private static bool IsReturnFarOff(StageContext stage, Entity body)
    {
        if (!body.TryGet(out RespawnTimer timer))
            return true;
        return timer.Until - stage.Tick >= MIN_SPECTATE_RETURN_TICKS;
    }
}
