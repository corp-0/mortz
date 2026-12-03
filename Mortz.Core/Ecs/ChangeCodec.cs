using System.Collections.Immutable;
using Mortz.Core.Terrain;

namespace Mortz.Core.Ecs;

public static class ChangeCodec
{
    private const byte SPAWNED = 1;
    private const byte DESPAWNED = 2;
    private const byte SET = 3;
    private const byte REMOVED = 4;
    private const byte RELATIONS = 5;
    private const byte CARVED = 6;
    private const byte TERRAIN = 7;

    public static byte[] Encode(WorldDelta delta) => Encode(delta.Tick, delta.Changes);

    public static byte[] Encode(StateFrame frame) => Encode(frame.Tick, frame.Entries);

    public static WorldDelta DecodeDelta(ReadOnlySpan<byte> bytes)
    {
        (int tick, ImmutableArray<EntityChange> changes) = Decode(bytes);
        return new WorldDelta(tick, changes);
    }

    public static StateFrame DecodeFrame(ReadOnlySpan<byte> bytes)
    {
        (int tick, ImmutableArray<EntityChange> entries) = Decode(bytes);
        return new StateFrame(tick, entries);
    }

    public static void WriteChanges(BinaryWriter writer, IReadOnlyList<EntityChange> changes)
    {
        writer.Write(changes.Count);
        foreach (EntityChange change in changes)
        {
            WriteChange(writer, change);
        }
    }

    public static ImmutableArray<EntityChange> ReadChanges(BinaryReader reader)
    {
        int count = ComponentIo.ReadCount(reader);
        ImmutableArray<EntityChange>.Builder changes = ImmutableArray.CreateBuilder<EntityChange>(count);
        for (int i = 0; i < count; i++)
        {
            changes.Add(ReadChange(reader));
        }

        return changes.MoveToImmutable();
    }

    private static byte[] Encode(int tick, IReadOnlyList<EntityChange> changes)
    {
        using MemoryStream stream = new();
        using (BinaryWriter writer = new(stream))
        {
            writer.Write(tick);
            WriteChanges(writer, changes);
        }

        return stream.ToArray();
    }

    private static (int Tick, ImmutableArray<EntityChange> Changes) Decode(ReadOnlySpan<byte> bytes)
    {
        using MemoryStream stream = new(bytes.ToArray(), writable: false);
        using BinaryReader reader = new(stream);
        int tick = reader.ReadInt32();
        ImmutableArray<EntityChange> changes = ReadChanges(reader);
        if (stream.Position != stream.Length)
            throw new InvalidDataException("Trailing bytes after the changes.");
        return (tick, changes);
    }

    private static void WriteChange(BinaryWriter writer, EntityChange change)
    {
        switch (change)
        {
            case Spawned spawned:
                writer.Write(SPAWNED);
                WriteId(writer, spawned.Entity);
                break;
            case Despawned despawned:
                writer.Write(DESPAWNED);
                WriteId(writer, despawned.Entity);
                break;
            case ComponentSet set:
                writer.Write(SET);
                WriteId(writer, set.Entity);
                PlainKind kind = (PlainKind)set.Value.Kind();
                writer.Write7BitEncodedInt(kind.Id);
                kind.Encode(writer, set.Value);
                break;
            case ComponentRemoved removed:
                writer.Write(REMOVED);
                WriteId(writer, removed.Entity);
                writer.Write7BitEncodedInt(ComponentNames.Find(removed.Kind).Id);
                break;
            case RelationsSet relations:
                writer.Write(RELATIONS);
                WriteId(writer, relations.Entity);
                writer.Write7BitEncodedInt(ComponentNames.Find(relations.Kind).Id);
                writer.Write(relations.Targets.Length);
                foreach (EntityId target in relations.Targets)
                {
                    WriteId(writer, target);
                }

                break;
            case TerrainCarved carved:
                writer.Write(CARVED);
                writer.Write(carved.X);
                writer.Write(carved.Y);
                writer.Write(carved.Radius);
                break;
            case TerrainState terrain:
                if (terrain.Data.Length > TerrainSync.MAX_PAYLOAD_BYTES)
                    throw new InvalidOperationException(
                        $"Terrain of {terrain.Data.Length} bytes exceeds {TerrainSync.MAX_PAYLOAD_BYTES}.");
                writer.Write(TERRAIN);
                writer.Write(terrain.MapId);
                writer.Write(terrain.Hash);
                writer.Write((byte)terrain.Encoding);
                ComponentIo.WriteBytes(writer, [.. terrain.Data]);
                break;
            default:
                throw new InvalidOperationException($"No codec for {change.GetType().Name}.");
        }
    }

    private static EntityChange ReadChange(BinaryReader reader)
    {
        byte tag = reader.ReadByte();
        return tag switch
        {
            SPAWNED => new Spawned(ReadId(reader)),
            DESPAWNED => new Despawned(ReadId(reader)),
            SET => ReadSet(reader),
            REMOVED => new ComponentRemoved(ReadId(reader), ReadKind<PlainKind>(reader).Name),
            RELATIONS => ReadRelations(reader),
            CARVED => new TerrainCarved(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()),
            TERRAIN => new TerrainState(ComponentIo.ReadString(reader), ComponentIo.ReadString(reader),
                ReadEncoding(reader), [.. ReadTerrainData(reader)]),
            _ => throw new InvalidDataException($"Unknown change tag {tag}."),
        };
    }

    private static ComponentSet ReadSet(BinaryReader reader)
    {
        EntityId entity = ReadId(reader);
        PlainKind kind = ReadKind<PlainKind>(reader);
        return new ComponentSet(entity, kind.Decode(reader));
    }

    private static RelationsSet ReadRelations(BinaryReader reader)
    {
        EntityId entity = ReadId(reader);
        RelationKind kind = ReadKind<RelationKind>(reader);
        int count = ComponentIo.ReadCount(reader);
        ImmutableArray<EntityId>.Builder targets = ImmutableArray.CreateBuilder<EntityId>(count);
        for (int i = 0; i < count; i++)
        {
            targets.Add(ReadId(reader));
        }

        return new RelationsSet(entity, kind.Name, targets.MoveToImmutable());
    }

    private static TKind ReadKind<TKind>(BinaryReader reader) where TKind : ComponentKind
    {
        int id = reader.Read7BitEncodedInt();
        if (id < 0 || id >= Registry.All.Length)
            throw new InvalidDataException($"Unknown component kind {id}.");
        if (Registry.All[id] is not TKind kind)
            throw new InvalidDataException($"{Registry.All[id].Name} is not a {typeof(TKind).Name}.");
        return kind;
    }

    private static TerrainSyncEncoding ReadEncoding(BinaryReader reader)
    {
        TerrainSyncEncoding encoding = (TerrainSyncEncoding)reader.ReadByte();
        if (encoding is not (TerrainSyncEncoding.CARVE_LOG or TerrainSyncEncoding.REMOVED_BITMAP))
            throw new InvalidDataException($"Unknown terrain encoding {(byte)encoding}.");
        return encoding;
    }

    private static byte[] ReadTerrainData(BinaryReader reader)
    {
        int length = reader.ReadInt32();
        if (length is < 0 or > TerrainSync.MAX_PAYLOAD_BYTES)
            throw new InvalidDataException($"Invalid terrain length {length}.");
        long remaining = reader.BaseStream.Length - reader.BaseStream.Position;
        if (length > remaining)
            throw new EndOfStreamException();
        return reader.ReadBytes(length);
    }

    private static void WriteId(BinaryWriter writer, EntityId id) => writer.Write7BitEncodedInt(id.Value);

    private static EntityId ReadId(BinaryReader reader)
    {
        int value = reader.Read7BitEncodedInt();
        if (value <= 0)
            throw new InvalidDataException($"Invalid entity id {value}.");
        return new EntityId(value);
    }
}
