using System.Collections.Immutable;
using Mortz.Core.Ecs;

namespace Mortz.Client.Console;

public abstract record ParsedLine;

public sealed record LineError(string Reason) : ParsedLine;

public sealed record CommandLine(ImmutableArray<ComponentValue> Commands) : ParsedLine;

public sealed record InspectLine(EntityId Entity) : ParsedLine;

public sealed record AdminLine(string Password) : ParsedLine;

public sealed record HelpLine : ParsedLine;

public sealed record ClearLine : ParsedLine;

public sealed record QuitLine : ParsedLine;
