using Mortz.Core.Ecs;

namespace Mortz.Core.Components;

[Component]
public readonly record struct Hook;

[Component]
public readonly record struct Thrower : IRelation;

[Component]
public readonly record struct RopeLength(float Value);
