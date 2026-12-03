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
        writer.Write(Registry.SCHEMA_HASH);
        ChangeCodec.WriteChanges(writer, changes);
    }

    public ImmutableArray<EntityChange>? Load(string name)
    {
        string path = PathOf(name);
        if (!File.Exists(path))
            return null;
        using FileStream stream = File.OpenRead(path);
        using BinaryReader reader = new(stream);
        if (reader.ReadUInt64() != Registry.SCHEMA_HASH)
            throw new InvalidDataException("It was saved with different components.");
        ImmutableArray<EntityChange> changes = ChangeCodec.ReadChanges(reader);
        if (stream.Position != stream.Length)
            throw new InvalidDataException("It has trailing bytes.");
        return changes;
    }

    private string PathOf(string name) => Path.Combine(directory, name + EXTENSION);
}
