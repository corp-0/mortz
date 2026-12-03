using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Helpers;

namespace Mortz.Core.Systems.Movement;

[System(Stage.MOTION, typeof(BodyCollisionSystem), Predicted = true)]
internal sealed class GroundSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity body, Position position, JumpStats stats) in stage.World.QueryWithout<Dead, Position, JumpStats>())
        {
            if (!stage.IsSubject(body))
                continue;
            bool isGrounded = BodyShape.IsOnGround(stage.World.Terrain!, position.Value);
            body.Toggle<Grounded>(isGrounded);
            if (!isGrounded)
            {
                int left = body.Get<Coyote>().Ticks;
                if (left > 0)
                    body.Set(new Coyote(left - 1));
                continue;
            }

            Vec2 velocity = body.Get<Velocity>().Value;
            if (velocity.Y > 0)
                body.Set(new Velocity(velocity with { Y = 0 }));
            body.Set(new JumpsLeft(stats.TotalJumps));
            float bonusSeconds = MathF.Abs(velocity.X) / 100f * stats.CoyoteBonusPer100Speed;
            int grace = Math.Min(stats.CoyoteMaxTicks, stats.CoyoteBaseTicks + (int)(bonusSeconds * SimConfig.TICK_RATE));
            body.Set(new Coyote(grace));
        }
    }
}
