using System.Collections.Immutable;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Core.Components;

public readonly record struct ConsumedInput(int Seq, PlayerInput Input);

[Component(To.ONLY_SERVER)]
public readonly record struct InputFrame(
    PlayerInput Applied,
    PlayerInput Raw,
    InputButtons Pressed,
    int LastSeq,
    ImmutableArray<ConsumedInput> Consumed);

[Component(To.ONLY_SERVER)]
public readonly record struct InputInbox(ImmutableArray<ConsumedInput> Inputs);

[Component(To.ONLY_SERVER)]
public readonly record struct InputBacklog(ImmutableArray<ConsumedInput> Pending);

[Component(To.ONLY_SERVER)]
public readonly record struct InputTokens(int Count);

[Component]
public readonly record struct InputAck(int Seq);

[Component]
public readonly record struct HeldButtons(InputButtons Value);

[Component(To.ONLY_SERVER)]
public readonly record struct MoveIntent(int Dir);

[Component(To.ONLY_SERVER)]
public readonly record struct HeldDirection(Vec2 Value);

[Component(To.ONLY_SERVER)]
public readonly record struct JumpPressed;

[Component(To.ONLY_SERVER)]
public readonly record struct DashPressed;

[Component(To.ONLY_SERVER)]
public readonly record struct ParryPressed;

[Component(To.ONLY_SERVER)]
public readonly record struct RopePressed(byte Aim);

public readonly record struct WeaponOrder(int Seq, byte Aim, InputButtons Pressed);

[Component(To.ONLY_SERVER)]
public readonly record struct WeaponOrders(ImmutableArray<WeaponOrder> Orders);

[Component(To.ONLY_SERVER)]
public readonly record struct SpawnRequested;
