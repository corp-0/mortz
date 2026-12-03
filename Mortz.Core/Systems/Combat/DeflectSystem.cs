using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Helpers;

namespace Mortz.Core.Systems.Combat;

[System(Stage.COMBAT, typeof(ShellFlightSystem), Predicted = true)]
internal sealed class DeflectSystem : ISystem
{
    public void Run(StageContext stage)
    {
        IReadOnlyList<(Entity Entity, ParryWindow A, Position B, ParryStats C)> parriers =
            stage.World.QueryWithout<Dead, ParryWindow, Position, ParryStats>();
        if (parriers.Count == 0)
            return;
        foreach ((Entity shell, ShellSeq _, Position position, Velocity velocity) in
                 stage.World.QueryWithout<Detonating, ShellSeq, Position, Velocity>())
        {
            if (!stage.IsSubject(shell))
                continue;
            foreach ((Entity body, ParryWindow window, Position feet, ParryStats stats) in parriers)
            {
                if (window.Until <= stage.Tick)
                    continue;
                if (!ShellFlight.IsDeflected(position.Value, velocity.Value, feet.Value, stats.Radius))
                    continue;
                Deflect(stage, shell, body, position.Value, velocity.Value);
                break;
            }
        }
    }

    private static void Deflect(StageContext stage, Entity shell, Entity body, Vec2 at, Vec2 velocity)
    {
        Entity parrier = body.GetTarget<Owner>();
        shell.Set(new Velocity(-velocity));
        foreach (Entity previous in shell.Targets<Actor>())
        {
            shell.Unrelate<Actor>(previous);
        }

        shell.Relate<Actor>(parrier);
        shell.Set(new Deflected());
        if (stage.IsSubject(body))
            body.RemoveIfPresent<ParryCooldown>();

        Entity deflection = stage.World.Spawn();
        deflection.Set(new Transient());
        deflection.Set(new Deflection());
        deflection.Set(new Position(at));
        deflection.Relate<Actor>(parrier);
    }
}
