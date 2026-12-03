using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Helpers;
using Mortz.Core.Terrain;

namespace Mortz.Core.Systems.Movement;

[System(Stage.MOTION, typeof(RopeSystem), Predicted = true)]
internal sealed class BodyCollisionSystem : ISystem
{
    public void Run(StageContext stage)
    {
        TerrainMask terrain = stage.World.Terrain!;
        foreach ((Entity body, BodyBox _, Position position, Velocity velocity) in
                 stage.World.QueryWithout<Dead, BodyBox, Position, Velocity>())
        {
            if (!stage.IsSubject(body))
                continue;
            Vec2 feet = position.Value;
            Vec2 speed = velocity.Value;
            MoveX(terrain, body.Has<Grounded>(), ref feet, ref speed);
            MoveY(terrain, ref feet, ref speed);
            body.Set(new Position(feet));
            body.Set(new Velocity(speed));
        }
    }

    private static void MoveX(TerrainMask terrain, bool isGrounded, ref Vec2 feet, ref Vec2 speed)
    {
        float dx = speed.X * SimConfig.DT;
        float sign = MathF.Sign(dx);
        for (float remaining = MathF.Abs(dx); remaining > 0; remaining -= 1)
        {
            float step = MathF.Min(1f, remaining);
            Vec2 next = feet with { X = feet.X + sign * step };
            if (!BodyShape.IsBlocked(terrain, next))
            {
                feet = next;
                continue;
            }

            if (isGrounded && TryStepUp(terrain, next, out Vec2 lifted))
            {
                feet = lifted;
                continue;
            }

            speed = speed with { X = 0 };
            return;
        }
    }

    private static bool TryStepUp(TerrainMask terrain, Vec2 blocked, out Vec2 lifted)
    {
        for (int lift = 1; lift <= SimConfig.STEP_UP_PIXELS; lift++)
        {
            lifted = blocked with { Y = blocked.Y - lift };
            if (!BodyShape.IsBlocked(terrain, lifted))
                return true;
        }

        lifted = default;
        return false;
    }

    private static void MoveY(TerrainMask terrain, ref Vec2 feet, ref Vec2 speed)
    {
        float dy = speed.Y * SimConfig.DT;
        float sign = MathF.Sign(dy);
        for (float remaining = MathF.Abs(dy); remaining > 0; remaining -= 1)
        {
            float step = MathF.Min(1f, remaining);
            Vec2 next = feet with { Y = feet.Y + sign * step };
            if (BodyShape.IsBlocked(terrain, next))
            {
                speed = speed with { Y = 0 };
                return;
            }

            feet = next;
        }
    }
}
