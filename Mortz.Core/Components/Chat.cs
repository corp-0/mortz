using Mortz.Core.Ecs;

namespace Mortz.Core.Components;

[Component]
public readonly record struct Said(string Text);

[Component]
public readonly record struct Rolled(int Value);

[Component]
public readonly record struct Speaker : IRelation;

[Component]
public readonly record struct Joined(string Name);

[Component]
public readonly record struct Left(string Name);

[Component]
public readonly record struct Typing;

[Component]
public readonly record struct Ping(int Ms);

[Component(To.ONLY_SERVER)]
public readonly record struct DiceState(ulong Value);
