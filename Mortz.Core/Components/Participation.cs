using Mortz.Core.Ecs;

namespace Mortz.Core.Components;

[Component]
public readonly record struct DeathView([property: WorldTick] int Until);

[Component]
public readonly record struct Spectating;
