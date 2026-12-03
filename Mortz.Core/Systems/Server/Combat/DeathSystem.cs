using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Helpers;
using Death = Mortz.Core.Components.Death;

namespace Mortz.Core.Systems.Server.Combat;

[System(Stage.COMBAT_RESULTS, typeof(DamageSystem))]
internal sealed class DeathSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return;
        RespawnRulesSnapshot respawn = match.Get<ModeRulesSetting>().Value.Respawn;
        float pit = stage.World.Terrain!.Height + SimConfig.DEATH_PIT_DEPTH;
        foreach ((Entity body, BodyBox _, Position position, Health health) in
                 stage.World.QueryWithout<Dead, BodyBox, Position, Health>())
        {
            Entity? cause = body.FindTarget<FatalHit>();
            if (position.Value.Y - SimConfig.PLAYER_HALF_HEIGHT * 2 > pit)
                Die(stage, respawn, body).Set(new Fell());
            else if (health.Value <= 0)
                Credit(Die(stage, respawn, body), cause);
            cause?.Despawn();
        }
    }

    private static void Credit(Entity death, Entity? cause)
    {
        if (cause is not { } damage)
            return;
        if (damage.FindTarget<Actor>() is { } killer)
            death.Relate<Actor>(killer);
        if (damage.FindTarget<Source>() is { } blast)
            death.Relate<Source>(blast);
        if (damage.Has<OwnGoal>())
            death.Set(new OwnGoal());
    }

    private static Entity Die(StageContext stage, RespawnRulesSnapshot respawn, Entity body)
    {
        body.Set(new Dead());
        body.Set(new Health(0));
        body.Set(new Velocity(Vec2.Zero));
        foreach (PlainKind kind in Registry.EndsAtDeath)
        {
            kind.Remove(body);
        }

        int previousDeaths = body.Find<DeathCount>()?.Value ?? 0;
        if (respawn.ReturnDelay(previousDeaths) is { } delay)
            body.Set(new RespawnTimer(checked(stage.Tick + delay)));

        Entity death = stage.World.Spawn();
        death.Set(new Transient());
        death.Set(new Death());
        death.Set(new Position(BodyShape.FindCenter(body.Get<Position>().Value)));
        death.Relate<Victim>(body.GetTarget<Owner>());
        return death;
    }
}
