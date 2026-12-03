using System.Text;
using Mortz.Core.Ecs;

namespace Mortz.Protocol.Net;

/// <summary>Length-capped reads for hand-written wire formats.</summary>
public static class NetIo
{
    public static void WriteArray(this BinaryWriter w, byte[] v)
    {
        w.Write(v.Length);
        w.Write(v);
    }

    public static byte[] ReadByteArray(this BinaryReader r)
    {
        int length = ReadArrayLength(r, sizeof(byte), NetConfig.MAX_BYTE_ARRAY_BYTES);
        byte[] value = r.ReadBytes(length);
        if (value.Length != length)
            throw new EndOfStreamException();
        return value;
    }

    /// <summary>Reads BinaryWriter's 7-bit UTF-8 string format with a byte cap.</summary>
    public static string ReadString(BinaryReader r)
    {
        int byteLength = ComponentIo.Read7BitEncodedInt(r);
        if (byteLength < 0 || byteLength > NetConfig.MAX_STRING_BYTES)
            throw new InvalidDataException($"Invalid string length {byteLength}.");
        EnsureRemaining(r, byteLength);
        byte[] bytes = r.ReadBytes(byteLength);
        if (bytes.Length != byteLength)
            throw new EndOfStreamException();
        return Encoding.UTF8.GetString(bytes);
    }

    private static int ReadArrayLength(BinaryReader r, int bytesPerElement, int maxCount)
    {
        int count = r.ReadInt32();
        if (count < 0 || count > maxCount)
            throw new InvalidDataException($"Invalid array length {count}.");
        long required = (long)count * bytesPerElement;
        EnsureRemaining(r, required);
        return count;
    }

    private static void EnsureRemaining(BinaryReader r, long required)
    {
        long remaining = r.BaseStream.Length - r.BaseStream.Position;
        if (required < 0 || required > remaining)
            throw new EndOfStreamException();
    }
}
