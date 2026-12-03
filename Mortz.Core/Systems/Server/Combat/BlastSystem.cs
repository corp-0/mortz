using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Combat;
using Mortz.Core.Systems.Helpers;
using Explosion = Mortz.Core.Components.Explosion;

namespace Mortz.Core.Systems.Server.Combat;

[System(Stage.IMPACT, typeof(ExplosionSystem))]
internal sealed class BlastSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return;
        CombatSnapshot combat = match.Get<CombatSetting>().Value;
        foreach ((Entity explosion, Explosion _, Transient _, Position position) in
                 stage.World.Query<Explosion, Transient, Position>())
        {
            Hurt(stage.World, combat, explosion, position.Value);
        }
    }

    private static void Hurt(World world, CombatSnapshot combat, Entity explosion, Vec2 at)
    {
        Entity? firer = explosion.FindTarget<Shooter>();
        Entity? owner = explosion.FindTarget<Actor>();
        bool isDeflected = explosion.Has<Deflected>();
        foreach ((Entity body, BodyBox _, Position feet) in world.QueryWithout<Dead, BodyBox, Position>())
        {
            if (!Blast.Reaches(world.Terrain!, feet.Value, at))
                continue;
            int amount = Blast.FindDamage(feet.Value, at, combat);
            if (amount == 0)
                continue;
            Entity damage = world.Spawn();
            damage.Set(new Damage(amount));
            damage.Relate<Recipient>(body);
            damage.Relate<Source>(explosion);
            if (owner is { } payer)
                damage.Relate<Actor>(payer);
            if (isDeflected && body.GetTarget<Owner>() == firer)
                damage.Set(new OwnGoal());
        }
    }
}
