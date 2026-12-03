using Mortz.Core.Ecs;

namespace Mortz.Core.Components;

[Component]
public readonly record struct ShellSeq(int Value);

[Component]
public readonly record struct ShellFuse([property: WorldTick] int Until) : IExpires;

[Component]
public readonly record struct Deflected;

[Component(To.ONLY_SERVER)]
public readonly record struct Detonating;

[Component]
public readonly record struct Shooter : IRelation;

[Component]
public readonly record struct Actor : IRelation;
