using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Systems.Movement;

namespace Mortz.Core.Systems.Combat;

[System(Stage.MOTION, typeof(StatsSystem), Predicted = true)]
internal sealed class ParrySystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity body, ParryPressed _, ParryStats stats) in stage.World.QueryWithout<Dead, ParryPressed, ParryStats>())
        {
            if (!stage.IsSubject(body))
                continue;
            if (body.Has<ParryCooldown>() || body.Has<ParryWindow>())
                continue;
            body.Set(new ParryWindow(stage.Tick + stats.WindowTicks));
            body.Set(new ParryCooldown(stage.Tick + stats.CooldownTicks));
        }
    }
}
