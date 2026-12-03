using Mortz.Core.Ecs;

namespace Mortz.Core.Components;

[Component]
public readonly record struct Session;

[Component]
public readonly record struct MapChoice(string Id, string Name, string Hash);

[Component]
public readonly record struct VictoryLapLength(int Ticks);

[Component]
public readonly record struct JoinInProgress;

[Component]
public readonly record struct ModeOption(string Id, string Name);

[Component]
public readonly record struct MapOption(string Id, string Name);

[Component]
public readonly record struct CheatRules;
