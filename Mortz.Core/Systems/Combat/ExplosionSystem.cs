using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Explosion = Mortz.Core.Components.Explosion;

namespace Mortz.Core.Systems.Combat;

[System(Stage.IMPACT, Predicted = true)]
internal sealed class ExplosionSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return;
        int radius = match.Get<CombatSetting>().Value.MortarCarveRadius;
        foreach ((Entity shell, Detonating _, Position position) in stage.World.Query<Detonating, Position>())
        {
            if (!stage.IsSubject(shell))
                continue;
            Explode(stage.World, shell, position.Value, radius);
            shell.Despawn();
        }
    }

    private static void Explode(World world, Entity shell, Vec2 at, int radius)
    {
        world.Carve((int)at.X, (int)at.Y, radius);

        Entity explosion = world.Spawn();
        explosion.Set(new Transient());
        explosion.Set(new Explosion(radius, shell.Get<ShellSeq>().Value));
        explosion.Set(new Position(at));
        if (shell.Has<Deflected>())
            explosion.Set(new Deflected());
        if (shell.FindTarget<Shooter>() is { } firer)
            explosion.Relate<Shooter>(firer);
        if (shell.FindTarget<Actor>() is { } credited)
            explosion.Relate<Actor>(credited);
    }
}
