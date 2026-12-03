using Mortz.Core.Terrain;

namespace Mortz.Client.Content;

public sealed class ContentMapSource : IMapSource
{
    private readonly Dictionary<string, MapPackage> _packages = new(StringComparer.Ordinal);
    private GameContent? _content;

    public MapSnapshot? Load(string mapId)
    {
        if (FindPackage(mapId) is not { } package)
            return null;
        return new MapSnapshot
        {
            MapId = package.MapId,
            DisplayName = package.DisplayName,
            Hash = package.Hash,
            Width = package.Width,
            Height = package.Height,
            SpawnPoints = package.SpawnPoints,
            Zones = package.Zones,
            InitialTerrain = package.InitialTerrain,
        };
    }

    public MapPackage? FindPackage(string mapId)
    {
        if (_packages.TryGetValue(mapId, out MapPackage? cached))
            return cached;
        _content ??= GameContent.Load();
        if (_content?.LoadMap(mapId) is not { } package)
            return null;
        _packages[mapId] = package;
        return package;
    }
}
