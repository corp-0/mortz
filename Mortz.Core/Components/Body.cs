using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Core.Components;

[Component]
public readonly record struct Position(Vec2 Value);

[Component]
public readonly record struct Velocity(Vec2 Value);

[Component]
public readonly record struct BodyBox;

[Component]
public readonly record struct Grounded;

[Component]
public readonly record struct Dead;

[Component]
public readonly record struct Health(int Value);

[Component]
public readonly record struct JumpsLeft(int Count);

[Component]
public readonly record struct Coyote(int Ticks);

[Component]
public readonly record struct Ammo(int Count);

[Component]
public readonly record struct Aim(byte Value);

[Component]
public readonly record struct FireFence(int Seq);

[Component]
public readonly record struct DeathCount(int Value);

[Component]
public readonly record struct SpawnSlot(int Index);

[Component]
public readonly record struct Owner : IRelation;

[Component]
public readonly record struct DashCooldown(int Until) : IExpires;

[Component]
public readonly record struct ParryWindow(int Until) : IExpires, IEndsAtDeath;

[Component]
public readonly record struct ParryCooldown(int Until) : IExpires;

[Component]
public readonly record struct RopeCooldown(int Until) : IExpires;

[Component]
public readonly record struct ReloadTimer(int Until);

[Component]
public readonly record struct SpawnImmunity(int Until) : IExpires, IEndsAtDeath;

[Component]
public readonly record struct RespawnTimer(int Until);
