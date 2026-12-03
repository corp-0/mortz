using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Combat;

namespace Mortz.Core.Systems.Server.Combat;

[System(Stage.MOTION, typeof(WeaponSystem))]
internal sealed class ShellCapSystem : ISystem
{
    public void Run(StageContext stage)
    {
        IReadOnlyList<(Entity Entity, ShellSeq A)> flying = stage.World.QueryWithout<Detonating, ShellSeq>();
        int excess = flying.Count - SimConfig.MAX_ACTIVE_MORTARS;
        for (int i = 0; i < excess; i++)
        {
            flying[i].Entity.Set(new Detonating());
        }
    }
}
