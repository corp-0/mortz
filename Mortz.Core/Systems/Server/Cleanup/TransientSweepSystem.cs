using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Cleanup;

[System(Stage.CLEANUP)]
internal sealed class TransientSweepSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity happening, Transient _) in stage.World.Query<Transient>())
        {
            happening.Despawn();
        }
    }
}
