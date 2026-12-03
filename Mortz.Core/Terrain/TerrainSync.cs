using System.IO.Compression;

namespace Mortz.Core.Terrain;

public readonly record struct TerrainCarve(short X, short Y, byte Radius);

public readonly record struct TerrainSyncPayload(TerrainSyncEncoding Encoding, byte[] Data);

/// <summary>Builds exact late-join terrain state using whichever representation
/// is smaller: compressed carve commands early in a match, or the compressed
/// removed-pixel bitmap after destruction becomes dense.</summary>
public static class TerrainSync
{
    // Bounds decompression work as well as memory. Longer matches fall back to
    // the bitmap, whose apply cost is fixed by map dimensions.
    public const int MAX_CARVES = 4_096;

    public const int MAX_MAP_SIDE = 8_192;

    public const int MAX_PAYLOAD_BYTES = MAX_MAP_SIDE * MAX_MAP_SIDE / 8 + 64 * 1024;

    public static TerrainSyncPayload Build(TerrainMask mask, IReadOnlyList<TerrainCarve> carves)
    {
        byte[] bitmap = mask.SerializeRemoved();
        if (carves.Count > MAX_CARVES)
            return new TerrainSyncPayload(TerrainSyncEncoding.REMOVED_BITMAP, bitmap);
        byte[] log = SerializeCarves(carves);
        return log.Length < bitmap.Length
            ? new TerrainSyncPayload(TerrainSyncEncoding.CARVE_LOG, log)
            : new TerrainSyncPayload(TerrainSyncEncoding.REMOVED_BITMAP, bitmap);
    }

    public static byte[] SerializeCarves(IReadOnlyList<TerrainCarve> carves)
    {
        if (carves.Count > MAX_CARVES)
            throw new InvalidDataException($"Too many terrain carves: {carves.Count}.");
        using MemoryStream compressed = new();
        using (DeflateStream deflate = new(compressed, CompressionLevel.Fastest, leaveOpen: true))
        using (BinaryWriter w = new(deflate))
        {
            w.Write(carves.Count);
            foreach (TerrainCarve carve in carves)
            {
                w.Write(carve.X);
                w.Write(carve.Y);
                w.Write(carve.Radius);
            }
        }
        return compressed.ToArray();
    }

    internal static void Apply(TerrainMask mask, TerrainSyncEncoding encoding, byte[] data,
        Action<int, int>? onRemoved = null)
    {
        if (encoding == TerrainSyncEncoding.REMOVED_BITMAP)
        {
            mask.ApplyRemoved(data, onRemoved);
            return;
        }
        if (encoding != TerrainSyncEncoding.CARVE_LOG)
            throw new InvalidDataException($"Unknown terrain encoding {(byte)encoding}.");

        foreach (TerrainCarve carve in ReadCarves(data))
        {
            foreach ((int px, int py) in mask.CarveCircle(carve.X, carve.Y, carve.Radius))
            {
                onRemoved?.Invoke(px, py);
            }
        }
    }

    public static List<TerrainCarve> ReadCarves(byte[] data)
    {
        using DeflateStream deflate = new(new MemoryStream(data, writable: false), CompressionMode.Decompress);
        using BinaryReader r = new(deflate);
        int count = r.ReadInt32();
        if (count is < 0 or > MAX_CARVES)
            throw new InvalidDataException($"Invalid terrain carve count {count}.");
        List<TerrainCarve> carves = new(count);
        for (int i = 0; i < count; i++)
        {
            carves.Add(new TerrainCarve(r.ReadInt16(), r.ReadInt16(), r.ReadByte()));
        }

        if (deflate.ReadByte() != -1)
            throw new InvalidDataException("Trailing terrain carve data.");
        return carves;
    }
}
