using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Systems.Combat;
using Mortz.Core.Systems.Helpers;

namespace Mortz.Core.Systems.Server.Combat;

[System(Stage.COMBAT, typeof(DeflectSystem))]
internal sealed class ContactSystem : ISystem
{
    public void Run(StageContext stage)
    {
        IReadOnlyList<(Entity Entity, BodyBox A, Position B, Health C)> bodies =
            stage.World.QueryWithout<Dead, BodyBox, Position, Health>();
        foreach ((Entity shell, ShellSeq _, Position position) in stage.World.QueryWithout<Detonating, ShellSeq, Position>())
        {
            Entity? owner = shell.FindTarget<Actor>();
            foreach ((Entity body, BodyBox _, Position feet, Health health) in bodies)
            {
                if (health.Value <= 0 || body.Has<ParryWindow>())
                    continue;
                if (body.GetTarget<Owner>() == owner)
                    continue;
                if (!BodyShape.IsInside(feet.Value, position.Value))
                    continue;
                shell.Set(new Detonating());
                break;
            }
        }
    }
}
