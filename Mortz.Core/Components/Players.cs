using Mortz.Core.Ecs;
using Mortz.Core.Identity;

namespace Mortz.Core.Components;

[Component]
public readonly record struct PlayerName(string Value);

[Component(To.ONLY_SERVER)]
public readonly record struct Origin(string Value);

[Component(To.ONLY_SERVER)]
public readonly record struct Arriving;

[Component(To.ONLY_SERVER)]
public readonly record struct Leaving;

[Component]
public readonly record struct Ready;

[Component]
public readonly record struct SwapPartner : IRelation;

[Component]
public readonly record struct Loading;

[Component]
public readonly record struct Spectator;

[Component(To.ONLY_SERVER)]
public readonly record struct SeatRequested;

[Component]
public readonly record struct Admin;

[Component]
public readonly record struct Appearance(byte Helmet, byte Body, ArmorColor ArmorColor);
