using Mortz.Content;
using Mortz.Core.Terrain;
using Serilog;

namespace Mortz.Server.Content;

public sealed class CatalogMapSource(ContentCatalog catalog, ILogger log) : IMapSource
{
    public MapSnapshot? Load(string mapId)
    {
        if (!catalog.TryGetMap(mapId, out ResolvedContent<MapManifest>? resolved) || resolved == null)
        {
            log.Error("logical map '{MapId}' was not found", mapId);
            return null;
        }
        MapDecodeResult result = MapDecoder.Decode(resolved.Winner);
        ContentLog.Print(log, result.Diagnostics);
        return result.Map is DecodedMap map ? new MapSnapshot
        {
            MapId = map.MapId,
            DisplayName = map.DisplayName,
            Hash = map.Hash,
            Width = map.Width,
            Height = map.Height,
            SpawnPoints = map.SpawnPoints,
            Zones = map.Zones,
            InitialTerrain = map.InitialTerrain,
        } : null;
    }
}
