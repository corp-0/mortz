using System.Collections.Immutable;
using Mortz.Core.Ecs;

namespace Mortz.Core.Components;

[Component(To.ONLY_SERVER)]
public readonly record struct AdminPassword(string Value);

[Component]
public readonly record struct AdminChallenge(ImmutableArray<byte> Value, [property: WorldTick] int Until) : IExpires;

[Component(To.ONLY_SERVER)]
public readonly record struct AdminAttempts(string Origin, double Tokens, [property: WorldTick] int Tick);

[Component(To.ONLY_SERVER)]
public readonly record struct AdminKey(ImmutableArray<byte> Value);

[Component(To.ONLY_SERVER)]
public readonly record struct AdminSequence(ulong Last);
