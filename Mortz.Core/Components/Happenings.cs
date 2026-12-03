using System.Collections.Immutable;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;

namespace Mortz.Core.Components;

[Component(To.ONLY_SERVER)]
public readonly record struct Transient;

[Component]
public readonly record struct Explosion(int Radius, int CarveSeq);

[Component]
public readonly record struct Death;

[Component]
public readonly record struct Deflection;

[Component]
public readonly record struct OwnGoal;

[Component]
public readonly record struct Victim : IRelation;

[Component(To.ONLY_SERVER)]
public readonly record struct Damage(int Amount);

[Component(To.ONLY_SERVER)]
public readonly record struct Recipient : IRelation;

[Component(To.ONLY_SERVER)]
public readonly record struct FatalHit : IRelation;

[Component]
public readonly record struct SettingsChanged(ImmutableArray<LobbySettingDelta> Deltas);

[Component]
public readonly record struct MatchStopped;

[Component]
public readonly record struct CheatUsed(string Line);

[Component]
public readonly record struct CommandRefused(uint Seq, string Reason);

[Component]
public readonly record struct Addressee : IRelation;
