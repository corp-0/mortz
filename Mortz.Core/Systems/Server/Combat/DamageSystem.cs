using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Combat;

[System(Stage.COMBAT_RESULTS)]
internal sealed class DamageSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return;
        bool isFriendlyFire = match.Get<ModeRulesSetting>().Value.FriendlyFire;
        foreach ((Entity damage, Damage amount) in stage.World.Query<Damage>())
        {
            if (damage.FindTarget<Recipient>() is not { } body || !IsHurtable(body))
            {
                damage.Despawn();
                continue;
            }

            if (IsSparedByFriendlyFire(isFriendlyFire, body.GetTarget<Owner>(), damage.FindTarget<Actor>()))
            {
                damage.Despawn();
                continue;
            }

            int health = body.Get<Health>().Value;
            if (amount.Amount < health)
            {
                body.Set(new Health(health - amount.Amount));
                damage.Despawn();
                continue;
            }

            body.Set(new Health(0));
            body.Relate<FatalHit>(damage);
        }
    }

    private static bool IsHurtable(Entity body)
    {
        if (body.Has<Dead>() || body.Has<SpawnImmunity>())
            return false;
        return body.TryGet(out Health health) && health.Value > 0;
    }

    private static bool IsSparedByFriendlyFire(bool isFriendlyFire, Entity victim, Entity? shooter)
    {
        if (isFriendlyFire)
            return false;
        if (shooter is not { } source || source == victim)
            return false;
        return victim.FindTarget<Squad>() is { } side && source.FindTarget<Squad>() == side;
    }
}
