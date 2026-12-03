using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Presence;

[System(Stage.SESSION)]
internal sealed class DepartureSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity player, Leaving _, PlayerName name) in stage.World.Query<Leaving, PlayerName>())
        {
            Entity line = stage.World.Spawn();
            line.Set(new Transient());
            line.Set(new Left(name.Value));
            foreach (Entity body in player.TargetedBy<Owner>())
            {
                body.Despawn();
            }

            player.Despawn();
        }
    }
}
