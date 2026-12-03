using System.Text;

namespace Mortz.Core.Ecs;

public static class ComponentIo
{
    public const int MAX_STRING_BYTES = 4 * 1024;
    public const int MAX_ARRAY_ELEMENTS = 64 * 1024;

    public static void WriteString(BinaryWriter writer, string? value)
    {
        string text = value ?? "";
        if (Encoding.UTF8.GetByteCount(text) > MAX_STRING_BYTES)
            text = text[..CountCharsThatFit(text)];
        writer.Write(text);
    }

    public static string ReadString(BinaryReader reader)
    {
        int byteLength = Read7BitEncodedInt(reader);
        if (byteLength is < 0 or > MAX_STRING_BYTES)
            throw new InvalidDataException($"Invalid string length {byteLength}.");
        EnsureRemaining(reader, byteLength);
        byte[] bytes = reader.ReadBytes(byteLength);
        return Encoding.UTF8.GetString(bytes);
    }

    public static int Read7BitEncodedInt(BinaryReader reader)
    {
        uint value = 0;
        for (int shift = 0; shift < 35; shift += 7)
        {
            byte next = reader.ReadByte();
            if (shift == 28 && (next & 0xF0) != 0)
                throw new InvalidDataException("Invalid 7-bit encoded int.");
            value |= (uint)(next & 0x7F) << shift;
            if ((next & 0x80) == 0)
                return unchecked((int)value);
        }

        throw new InvalidDataException("Invalid 7-bit encoded int.");
    }

    public static int ReadCount(BinaryReader reader)
    {
        int count = reader.ReadInt32();
        if (count < 0 || count > MAX_ARRAY_ELEMENTS)
            throw new InvalidDataException($"Invalid array length {count}.");
        EnsureRemaining(reader, count);
        return count;
    }

    public static void WriteBytes(BinaryWriter writer, byte[] bytes)
    {
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    public static byte[] ReadBytes(BinaryReader reader)
    {
        int count = ReadCount(reader);
        return reader.ReadBytes(count);
    }

    private static int CountCharsThatFit(string text)
    {
        int byteCount = 0;
        int charCount = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            byteCount += rune.Utf8SequenceLength;
            if (byteCount > MAX_STRING_BYTES)
                break;
            charCount += rune.Utf16SequenceLength;
        }

        return charCount;
    }

    private static void EnsureRemaining(BinaryReader reader, long required)
    {
        long remaining = reader.BaseStream.Length - reader.BaseStream.Position;
        if (required > remaining)
            throw new EndOfStreamException();
    }
}
