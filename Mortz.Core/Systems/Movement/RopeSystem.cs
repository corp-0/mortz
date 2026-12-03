using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Helpers;

namespace Mortz.Core.Systems.Movement;

[System(Stage.MOTION, typeof(JumpSystem), typeof(DashSystem), Predicted = true)]
internal sealed class RopeSystem : ISystem
{
    private const float SUB_STEP = 4f;

    public void Run(StageContext stage)
    {
        DropOrphanHooks(stage);
        LetGoOnJump(stage);
        ThrowOrRelease(stage);
        FlyHooks(stage);
        PullBodies(stage);
    }

    private static void DropOrphanHooks(StageContext stage)
    {
        foreach ((Entity hook, Hook _) in stage.World.Query<Hook>())
        {
            if (!stage.IsSubject(hook))
                continue;
            if (hook.FindTarget<Thrower>() is { } body && !body.Has<Dead>())
                continue;
            hook.Despawn();
        }
    }

    private static void LetGoOnJump(StageContext stage)
    {
        foreach ((Entity body, JumpPressed _, RopeStats stats) in stage.World.QueryWithout<Dead, JumpPressed, RopeStats>())
        {
            if (!stage.IsSubject(body))
                continue;
            if (body.FindTargetedBy<Thrower>() is not { } hook)
                continue;
            if (!hook.Has<RopeLength>())
                continue;
            hook.Despawn();
            body.Set(new RopeCooldown(stage.Tick + stats.ReleaseCooldownTicks));
        }
    }

    private static void ThrowOrRelease(StageContext stage)
    {
        foreach ((Entity body, RopePressed pressed, RopeStats stats) in stage.World.QueryWithout<Dead, RopePressed, RopeStats>())
        {
            if (!stage.IsSubject(body))
                continue;
            if (body.FindTargetedBy<Thrower>() is { } hook)
            {
                int cooldown = stats.MissCooldownTicks;
                if (hook.Has<RopeLength>())
                    cooldown = stats.ReleaseCooldownTicks;
                hook.Despawn();
                body.Set(new RopeCooldown(stage.Tick + cooldown));
                continue;
            }

            if (body.Has<RopeCooldown>())
                continue;
            Entity thrown = stage.World.Spawn();
            thrown.Set(new Hook());
            thrown.Set(new Position(BodyShape.FindCenter(body.Get<Position>().Value)));
            thrown.Set(new Velocity(PlayerInput.AimToDir(pressed.Aim) * stats.Speed));
            thrown.Relate<Thrower>(body);
        }
    }

    private static void FlyHooks(StageContext stage)
    {
        foreach ((Entity hook, Hook _, Position position, Velocity velocity) in
                 stage.World.Query<Hook, Position, Velocity>())
        {
            if (!stage.IsSubject(hook))
                continue;
            Entity body = hook.FindTarget<Thrower>() ?? throw new InvalidOperationException($"Hook {hook} has no body.");
            RopeStats stats = body.Get<RopeStats>();
            Vec2 center = BodyShape.FindCenter(body.Get<Position>().Value);
            Vec2 point = position.Value;
            float distance = stats.Speed * SimConfig.DT;
            Vec2 direction = velocity.Value * (1f / stats.Speed);
            bool hasBitten = false;
            for (float moved = 0; moved < distance && !hasBitten; moved += SUB_STEP)
            {
                point += direction * MathF.Min(SUB_STEP, distance - moved);
                hasBitten = stage.World.Terrain!.IsSolid((int)point.X, (int)point.Y);
            }

            hook.Set(new Position(point));
            if (hasBitten)
            {
                hook.Remove<Velocity>();
                hook.Set(new RopeLength(MathF.Max(SimConfig.ROPE_MIN_LENGTH, (point - center).Length())));
                continue;
            }

            if ((point - center).Length() <= stats.MaxRange)
                continue;
            hook.Despawn();
            body.Set(new RopeCooldown(stage.Tick + stats.MissCooldownTicks));
        }
    }

    private static void PullBodies(StageContext stage)
    {
        foreach ((Entity hook, Hook _, Position anchor, RopeLength length) in
                 stage.World.Query<Hook, Position, RopeLength>())
        {
            if (!stage.IsSubject(hook))
                continue;
            Entity body = hook.FindTarget<Thrower>() ?? throw new InvalidOperationException($"Hook {hook} has no body.");
            RopeStats stats = body.Get<RopeStats>();
            float rest = MathF.Max(SimConfig.ROPE_MIN_LENGTH, length.Value - stats.ShortenSpeed * SimConfig.DT);
            hook.Set(new RopeLength(rest));
            Vec2 toAnchor = anchor.Value - BodyShape.FindCenter(body.Get<Position>().Value);
            float distance = toAnchor.Length();
            if (distance < rest || distance < 1e-3f)
                continue;
            Vec2 velocity = body.Get<Velocity>().Value;
            body.Set(new Velocity(velocity + toAnchor / distance * (stats.PullAccel * SimConfig.DT)));
        }
    }
}
