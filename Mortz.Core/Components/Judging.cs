using Mortz.Core.Ecs;
using Mortz.Core.Match.Events;

namespace Mortz.Core.Components;

[Component]
public readonly record struct Streak(int Count);

[Component(To.ONLY_SERVER)]
public readonly record struct KillChain(int Count, [property: WorldTick] int Tick);

[Component(To.ONLY_SERVER)]
public readonly record struct Nemesis : IRelation;

[Component(To.ONLY_SERVER)]
public readonly record struct WipeRun([property: WorldTick] int Tick);

[Component(To.ONLY_SERVER)]
public readonly record struct Casualty : IRelation;

[Component(To.ONLY_SERVER)]
public readonly record struct SuicideRun(int Count, [property: WorldTick] int Tick);

[Component]
public readonly record struct GameEvent(GameEventKind Kind, byte Magnitude, byte Detail);
