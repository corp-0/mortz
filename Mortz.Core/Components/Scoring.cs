using Mortz.Core.Ecs;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Match.Teams;

namespace Mortz.Core.Components;

[Component]
public readonly record struct Kills(int Value);

[Component]
public readonly record struct TeamSide(Team Value);

[Component]
public readonly record struct Squad : IRelation;

[Component]
public readonly record struct PlayStart([property: WorldTick] int Tick);

[Component]
public readonly record struct Fell;

[Component]
public readonly record struct Source : IRelation;

[Component]
public readonly record struct DeathCause(DeathKind Kind);

[Component]
public readonly record struct FirstBloodTaken;

[Component]
public readonly record struct Winner : IRelation;

[Component]
public readonly record struct FinalBlow : IRelation;

[Component]
public readonly record struct OnMatchPoint(int Remaining);

[Component]
public readonly record struct Leader : IRelation;

[Component]
public readonly record struct Wins(int Count);
