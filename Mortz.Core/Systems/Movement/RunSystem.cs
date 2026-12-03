using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Core.Systems.Movement;

[System(Stage.MOTION, typeof(StatsSystem), Predicted = true)]
internal sealed class RunSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity body, Velocity velocity, MoveIntent move, RunStats stats) in
                 stage.World.QueryWithout<Dead, Velocity, MoveIntent, RunStats>())
        {
            if (!stage.IsSubject(body))
                continue;
            bool isGrounded = body.Has<Grounded>();
            float target = move.Dir * stats.MaxSpeed;
            float rate = stats.AirAccel * 0.5f;
            if (move.Dir != 0 && isGrounded)
                rate = stats.GroundAccel;
            else if (move.Dir != 0)
                rate = stats.AirAccel;
            else if (isGrounded)
                rate = stats.GroundFriction;
            float x = MoveToward(velocity.Value.X, target, rate * SimConfig.DT);
            body.Set(new Velocity(velocity.Value with { X = x }));
        }
    }

    private static float MoveToward(float from, float to, float maxDelta)
    {
        if (MathF.Abs(to - from) <= maxDelta)
            return to;
        return from + MathF.Sign(to - from) * maxDelta;
    }
}
