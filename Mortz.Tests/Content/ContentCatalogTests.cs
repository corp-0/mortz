using System.Text;
using Mortz.Content;
using Xunit;

namespace Mortz.Tests.Content;

public sealed class ContentCatalogTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"mortz-content-{Guid.NewGuid():N}");

    [Fact]
    public void HashIncludesWinningTomlBytesAndAllLayers()
    {
        string pack = AddPack("Base", "base", 0);
        string mapDirectory = AddMap(pack, "arena", "Arena");
        ContentCatalog catalog = Assert.IsType<ContentCatalog>(ContentCatalog.Load(_root).Catalog);
        Assert.True(catalog.TryGetMap("arena", out ResolvedContent<MapManifest>? arena));
        string original = Assert.IsType<MapSourceSnapshot>(
            MapSourceSnapshot.Read(arena!.Winner).Value).CompatibilityHash;

        File.AppendAllText(Path.Combine(mapDirectory, "map.toml"), "# changed\n");
        string manifestChanged = Assert.IsType<MapSourceSnapshot>(
            MapSourceSnapshot.Read(arena.Winner).Value).CompatibilityHash;
        using (FileStream stream = File.Open(Path.Combine(mapDirectory, "solid.png"), FileMode.Append))
            stream.WriteByte(42);
        string layerChanged = Assert.IsType<MapSourceSnapshot>(
            MapSourceSnapshot.Read(arena.Winner).Value).CompatibilityHash;

        Assert.NotEqual(original, manifestChanged);
        Assert.NotEqual(manifestChanged, layerChanged);
        Assert.Equal(4, original.Split(':').Length);
        Assert.All(original.Split(':'), part => Assert.Equal(64, part.Length));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string AddPack(string directoryName, string id, int loadOrder)
    {
        string directory = Path.Combine(_root, directoryName);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "content_pack.toml"),
            $"id = \"org.mortz.{id}\"\nname = \"{id}\"\nversion = \"1.0.0\"\nload_order = {loadOrder}\n");
        return directory;
    }

    private static string AddMap(string packDirectory, string id, string name)
    {
        string directory = Path.Combine(packDirectory, "maps", id);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "map.toml"),
            TomlModel.Write(new MapManifest { Name = name, SuggestedPlayers = 4 }));
        foreach (string layer in new[] { "background.png", "solid.png", "destructible.png" })
        {
            File.WriteAllBytes(Path.Combine(directory, layer), Encoding.UTF8.GetBytes(layer));
        }
        return directory;
    }
}
