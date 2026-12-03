using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Helpers;

namespace Mortz.Core.Systems.Movement;

[System(Stage.MOTION, typeof(StatsSystem), Predicted = true)]
internal sealed class GravitySystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity body, Position position, Velocity velocity, FallStats stats) in
                 stage.World.QueryWithout<Dead, Position, Velocity, FallStats>())
        {
            if (!stage.IsSubject(body))
                continue;
            int wall = BodyShape.FindWall(stage.World.Terrain!, position.Value);
            int dir = body.Find<MoveIntent>()?.Dir ?? 0;
            bool isWallSliding = !body.Has<Grounded>() && velocity.Value.Y > 0 && wall != 0 && dir == wall;
            float maxFall = stats.MaxFallSpeed;
            if (isWallSliding)
                maxFall = stats.WallSlideMaxFall;
            float y = MathF.Min(velocity.Value.Y + stats.Gravity * SimConfig.DT, maxFall);
            body.Set(new Velocity(velocity.Value with { Y = y }));
        }
    }
}
