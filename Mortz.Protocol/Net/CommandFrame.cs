using Mortz.Core.Auth;
using Mortz.Core.Ecs;

namespace Mortz.Protocol.Net;

public readonly record struct AdminSignature(ulong Sequence, byte[] Tag);

public sealed record CommandFrame(uint Seq, ComponentValue Command, AdminSignature? Signature);

public static class CommandFrames
{
    public const int MAX_BYTES = 16 * 1024;
    public const byte ADMIN_ACTION = 0;

    public static byte[] Encode(CommandFrame frame)
    {
        using MemoryStream stream = new();
        using (BinaryWriter writer = new(stream))
        {
            writer.Write(frame.Seq);
            writer.Write(SignablePayload(frame.Command));
            writer.Write(frame.Signature is not null);
            if (frame.Signature is { } signature)
            {
                writer.Write(signature.Sequence);
                writer.Write(signature.Tag);
            }
        }

        return WireFrame.Wrap(WireKind.COMMAND, stream.ToArray());
    }

    public static byte[] SignablePayload(ComponentValue command)
    {
        using MemoryStream stream = new();
        using (BinaryWriter writer = new(stream))
        {
            PlainKind kind = (PlainKind)command.Kind();
            writer.Write7BitEncodedInt(kind.Id);
            kind.Encode(writer, command);
        }

        return stream.ToArray();
    }

    public static CommandFrame? TryDecode(ReadOnlySpan<byte> frame)
    {
        if (!WireFrame.TryUnwrap(frame, WireKind.COMMAND, MAX_BYTES, out byte[] body))
            return null;
        try
        {
            using MemoryStream stream = new(body, writable: false);
            using BinaryReader reader = new(stream);
            uint seq = reader.ReadUInt32();
            int kindId = ComponentIo.Read7BitEncodedInt(reader);
            if (kindId < 0 || kindId >= Registry.All.Length)
                return null;
            if (Registry.All[kindId] is not PlainKind kind || !Registry.Commands.Contains(kind))
                return null;
            ComponentValue command = kind.Decode(reader);
            AdminSignature? signature = null;
            if (reader.ReadBoolean())
                signature = new AdminSignature(reader.ReadUInt64(), reader.ReadBytes(AdminCrypto.TAG_BYTES));
            if (stream.Position != stream.Length)
                return null;
            if (signature is { Tag.Length: not AdminCrypto.TAG_BYTES })
                return null;
            return new CommandFrame(seq, command, signature);
        }
        catch (Exception exception) when (exception is EndOfStreamException or InvalidDataException
                                              or ArgumentException or IOException)
        {
            return null;
        }
    }
}
