using Mortz.Core.Sim;
using Mortz.Core.Sim.Modifiers;

namespace Mortz.Core.Terrain;

public sealed record MapSnapshot
{
    public required string MapId { get; init; }
    public required string DisplayName { get; init; }
    public required string Hash { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required SpawnPoint[] SpawnPoints { get; init; }
    public MapZones Zones { get; init; } = MapZones.None;
    public required TerrainMask InitialTerrain { get; init; }

    public TerrainMask BuildMask() => InitialTerrain.Copy();
}
