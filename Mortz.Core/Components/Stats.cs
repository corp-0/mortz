using System.Collections.Immutable;
using Mortz.Core.Ecs;
using Mortz.Core.Sim.Modifiers;

namespace Mortz.Core.Components;

[Component]
public readonly record struct RunStats(float MaxSpeed, float GroundAccel, float GroundFriction, float AirAccel);

[Component]
public readonly record struct FallStats(float Gravity, float MaxFallSpeed, float WallSlideMaxFall);

[Component]
public readonly record struct JumpStats(
    int TotalJumps,
    float JumpSpeed,
    float AirJumpSpeed,
    float WallJumpSpeedY,
    float WallJumpKickX,
    int CoyoteBaseTicks,
    float CoyoteBonusPer100Speed,
    int CoyoteMaxTicks);

[Component]
public readonly record struct DashStats(float Speed, int CooldownTicks);

[Component]
public readonly record struct RopeStats(
    float Speed,
    float MaxRange,
    float PullAccel,
    float ShortenSpeed,
    int ReleaseCooldownTicks,
    int MissCooldownTicks);

[Component]
public readonly record struct ParryStats(float Radius, int WindowTicks, int CooldownTicks);

[Component]
public readonly record struct WeaponStats(int MaxAmmo, int ReloadPerShellTicks);

[Component]
public readonly record struct VitalStats(int MaxHealth);

[Component]
public readonly record struct ModifierEffect(ModifierId Id, ImmutableArray<StatChange> Changes);

[Component]
public readonly record struct Bearer : IRelation;
