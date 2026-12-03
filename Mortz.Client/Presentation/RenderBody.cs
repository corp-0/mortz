using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Client.Presentation;

public readonly record struct RenderBody(
    EntityId Body,
    EntityId Player,
    Vec2 Position,
    Vec2 Velocity,
    byte Aim,
    int Health,
    int MaxHealth,
    bool IsAlive,
    int ParryTicks,
    int ParryCooldownTicks,
    float ParryRadius,
    int SpawnImmunityTicks,
    int Ammo,
    int MaxAmmo,
    int ReloadTicks,
    int ReloadPerShellTicks,
    int DashCooldownTicks,
    int RopeCooldownTicks,
    Vec2? Hook,
    int Streak)
{
    public Vec2 BodyCenter => Position with { Y = Position.Y - SimConfig.PLAYER_HALF_HEIGHT };

    public bool IsAtCriticalHealth => IsAlive && Health * 3 <= MaxHealth;

    public static RenderBody? Read(Entity body, int tick, Vec2 position, Vec2? hook)
    {
        if (!body.Has<Position>() || body.FindTarget<Owner>() is not { } player)
            return null;
        return new RenderBody(
            body.Id,
            player.Id,
            position,
            body.Find<Velocity>()?.Value ?? Vec2.Zero,
            body.Find<Aim>()?.Value ?? 0,
            body.Find<Health>()?.Value ?? 0,
            body.Find<VitalStats>()?.MaxHealth ?? 1,
            !body.Has<Dead>(),
            CountLeft(body.Find<ParryWindow>()?.Until, tick),
            CountLeft(body.Find<ParryCooldown>()?.Until, tick),
            body.Find<ParryStats>()?.Radius ?? 0,
            CountLeft(body.Find<SpawnImmunity>()?.Until, tick),
            body.Find<Ammo>()?.Count ?? 0,
            body.Find<WeaponStats>()?.MaxAmmo ?? 1,
            CountLeft(body.Find<ReloadTimer>()?.Until, tick),
            body.Find<WeaponStats>()?.ReloadPerShellTicks ?? 1,
            CountLeft(body.Find<DashCooldown>()?.Until, tick),
            CountLeft(body.Find<RopeCooldown>()?.Until, tick),
            hook,
            body.Find<Streak>()?.Count ?? 0);
    }

    private static int CountLeft(int? until, int tick)
    {
        if (until is not { } end)
            return 0;
        return Math.Max(0, end - tick);
    }
}
