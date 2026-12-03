using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Helpers;

namespace Mortz.Core.Systems.Movement;

[System(Stage.MOTION, typeof(RunSystem), typeof(GravitySystem), Predicted = true)]
internal sealed class JumpSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity body, JumpPressed _, JumpStats stats) in stage.World.QueryWithout<Dead, JumpPressed, JumpStats>())
        {
            if (!stage.IsSubject(body))
                continue;
            if (body.FindTargetedBy<Thrower>() is { } hook && hook.Has<RopeLength>())
                continue;

            Vec2 velocity = body.Get<Velocity>().Value;
            int wall = BodyShape.FindWall(stage.World.Terrain!, body.Get<Position>().Value);
            if (body.Has<Grounded>() || body.Get<Coyote>().Ticks > 0)
            {
                body.Set(new Velocity(velocity with { Y = -stats.JumpSpeed }));
                body.RemoveIfPresent<Grounded>();
                body.Set(new Coyote(0));
                body.Set(new JumpsLeft(stats.TotalJumps - 1));
            }
            else if (wall != 0)
            {
                body.Set(new Velocity(new Vec2(-wall * stats.WallJumpKickX, -stats.WallJumpSpeedY)));
                body.Set(new JumpsLeft(stats.TotalJumps - 1));
            }
            else if (body.Get<JumpsLeft>().Count > 0)
            {
                body.Set(new Velocity(velocity with { Y = -stats.AirJumpSpeed }));
                body.Set(new JumpsLeft(body.Get<JumpsLeft>().Count - 1));
            }
        }
    }
}
