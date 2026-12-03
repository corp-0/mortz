using Mortz.Core.Ecs;

namespace Mortz.Core.Components;

[Component]
public readonly record struct CaptureProgress(decimal Value);

[Component]
public readonly record struct Occupying;

[Component]
public readonly record struct Absence(int Ticks);

[Component]
public readonly record struct Decaying;
