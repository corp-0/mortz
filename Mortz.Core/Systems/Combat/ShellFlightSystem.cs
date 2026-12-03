using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Helpers;
using Mortz.Core.Terrain;

namespace Mortz.Core.Systems.Combat;

[System(Stage.COMBAT, Predicted = true)]
internal sealed class ShellFlightSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return;
        CombatSnapshot combat = match.Get<CombatSetting>().Value;
        TerrainMask terrain = stage.World.Terrain!;
        foreach ((Entity shell, ShellSeq _, Position position, Velocity velocity) in
                 stage.World.QueryWithout<Detonating, ShellSeq, Position, Velocity>())
        {
            if (!stage.IsSubject(shell))
                continue;
            if (!shell.Has<ShellFuse>())
            {
                shell.Set(new Detonating());
                continue;
            }

            Vec2 at = position.Value;
            Vec2 speed = velocity.Value;
            bool hasHit = ShellFlight.Fly(terrain, combat, stage.World.Zones, ref at, ref speed);
            shell.Set(new Position(at));
            shell.Set(new Velocity(speed));
            if (hasHit)
                shell.Set(new Detonating());
        }
    }
}
