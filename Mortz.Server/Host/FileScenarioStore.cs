using System.Collections.Immutable;
using Mortz.Core.Ecs;
using Mortz.Core.Systems;

namespace Mortz.Server.Host;

public sealed class FileScenarioStore(string directory) : IScenarioStore
{
    private const string EXTENSION = ".scenario";

    public void Save(string name, ImmutableArray<EntityChange> changes)
    {
        Directory.CreateDirectory(directory);
        using FileStream stream = File.Create(PathOf(name));
        using BinaryWriter writer = new(stream);
        ChangeCodec.WriteChanges(writer, changes);
    }

    public ImmutableArray<EntityChange>? Load(string name)
    {
        string path = PathOf(name);
        if (!File.Exists(path))
            return null;
        try
        {
            using FileStream stream = File.OpenRead(path);
            using BinaryReader reader = new(stream);
            return ChangeCodec.ReadChanges(reader);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            return null;
        }
    }

    private string PathOf(string name) => Path.Combine(directory, name + EXTENSION);
}
