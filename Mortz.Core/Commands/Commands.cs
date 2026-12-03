using System.Collections.Immutable;
using Mortz.Core.Ecs;

namespace Mortz.Core.Commands;

public interface IAdminOnly;

public interface IChatLine;

[Component(To.ONLY_SERVER)]
public readonly record struct Issuer : IRelation;

[Component(To.ONLY_SERVER)]
public readonly record struct Refused(string Reason);

[Command]
public readonly record struct SetReady(bool IsReady);

[Command]
public readonly record struct JoinTeam(EntityId Team);

[Command]
public readonly record struct OfferSwap(EntityId Target);

[Command]
public readonly record struct EditRules(ImmutableArray<byte> Config) : IAdminOnly;

[Command]
public readonly record struct EditMode(string Id) : IAdminOnly;

[Command]
public readonly record struct EditMap(string Id) : IAdminOnly;

[Command]
public readonly record struct Loaded(EntityId Match);

[Command]
[Verb("endmatch", Description = "End the current match and return everyone to the lobby (admin only).")]
public readonly record struct EndMatch : IAdminOnly;

[Command]
public readonly record struct SendChat(string Text) : IChatLine;

[Command]
[Verb("roll", Description = "Roll a number from 1 to 100 for everyone to see.", IsForEveryone = true)]
public readonly record struct RollDice : IChatLine;

[Command]
public readonly record struct SetTyping(bool IsTyping);

[Command]
public readonly record struct ClaimAdmin;

[Command]
public readonly record struct ProveAdmin(ImmutableArray<byte> Proof);
