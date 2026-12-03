using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Core.Systems.Movement;

[System(Stage.MOTION, typeof(JumpSystem), Predicted = true)]
internal sealed class DashSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity body, DashPressed _, HeldDirection direction, DashStats stats) in
                 stage.World.QueryWithout<Dead, DashPressed, HeldDirection, DashStats>())
        {
            if (!stage.IsSubject(body))
                continue;
            if (body.Has<DashCooldown>())
                continue;
            if (direction.Value == Vec2.Zero)
                continue;
            Vec2 velocity = body.Get<Velocity>().Value;
            body.Set(new Velocity(velocity + direction.Value * stats.Speed));
            body.Set(new DashCooldown(stage.Tick + stats.CooldownTicks));
        }
    }
}
