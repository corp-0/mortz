using Mortz.Content;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Terrain;

namespace Mortz.Server;

/// <summary>The server's entire boot input: one immutable engine-free value a
/// test can build.</summary>
public sealed record ServerBoot
{
    public required MapSnapshot Map { get; init; }
    public required MatchConfig Rules { get; init; }
    public required ContentCatalog Catalog { get; init; }
    public required string AdminPassword { get; init; }
    public required string Name { get; init; }
    public required int GamePort { get; init; }
    public required int QueryPort { get; init; }
    public bool SteamPublic { get; init; }

    /// <summary>Published to Steam so favorites survive a new FakeIP. Empty when not public.</summary>
    public string ServerId { get; init; } = "";

    /// <summary>The root of all server randomness. Chance enters the process once, at load.</summary>
    public required int Seed { get; init; }

    public required bool NetStats { get; init; }

    public int VictoryLapTicks { get; init; } = 7 * SimConfig.TICK_RATE;

    public required bool AllowJoinInProgress { get; init; }

    public bool Cheats { get; init; }
}
