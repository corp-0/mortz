using Mortz.Core.Terrain;

namespace Mortz.Protocol.Net;

/// <summary>The first byte of every transport message. 0 is never valid.</summary>
public enum WireKind : byte
{
    /// <summary><c>[packet]</c>, client to server.</summary>
    INPUTS = 3,

    /// <summary><c>[u8 type][body]</c>: admission handshake, see AdmissionWire. The only kind a
    /// peer may send before admission.</summary>
    ADMISSION = 4,

    DELTA = 5,

    STATE = 6,

    COMMAND = 7,

    DELTA_PART = 8,
}

public static class WireFrame
{
    /// <summary>GNS silently sends unreliable messages above this size reliably (15 x 1100 bytes).</summary>
    public const int MAX_UNRELIABLE_BYTES = 15 * 1100;

    /// <summary>Largest frame the server accepts.</summary>
    public const int MAX_FRAME_BYTES = 1 + NetConfig.MAX_MESSAGE_BYTES;

    public const int MAX_DELTA_PART_BYTES = NetConfig.MAX_MESSAGE_BYTES;

    public const int MAX_DELTA_BYTES = 2 * TerrainSync.MAX_PAYLOAD_BYTES;

    public static WireKind KindOf(ReadOnlySpan<byte> frame) => frame.IsEmpty ? 0 : (WireKind)frame[0];

    public static List<byte[]> WrapDelta(byte[] body)
    {
        if (body.Length > MAX_DELTA_BYTES)
            throw new InvalidOperationException($"A delta of {body.Length} bytes exceeds {MAX_DELTA_BYTES}.");
        List<byte[]> frames = [];
        int offset = 0;
        while (body.Length - offset > MAX_DELTA_PART_BYTES)
        {
            frames.Add(Wrap(WireKind.DELTA_PART, body.AsSpan(offset, MAX_DELTA_PART_BYTES)));
            offset += MAX_DELTA_PART_BYTES;
        }

        frames.Add(Wrap(WireKind.DELTA, body.AsSpan(offset)));
        return frames;
    }

    public static byte[] Wrap(WireKind kind, ReadOnlySpan<byte> body)
    {
        byte[] frame = new byte[1 + body.Length];
        frame[0] = (byte)kind;
        body.CopyTo(frame.AsSpan(1));
        return frame;
    }

    public static bool TryUnwrap(ReadOnlySpan<byte> frame, WireKind kind, int maxBodyBytes, out byte[] body)
    {
        body = [];
        if (frame.Length < 1 || KindOf(frame) != kind || frame.Length - 1 > maxBodyBytes)
            return false;
        body = [.. frame[1..]];
        return true;
    }

    public static byte[] Inputs(ReadOnlySpan<byte> packet)
    {
        byte[] frame = new byte[1 + packet.Length];
        frame[0] = (byte)WireKind.INPUTS;
        packet.CopyTo(frame.AsSpan(1));
        return frame;
    }

    public static bool TryReadInputs(ReadOnlySpan<byte> frame, int maxPacketBytes, out byte[] packet)
    {
        packet = [];
        if (frame.Length < 1 || KindOf(frame) != WireKind.INPUTS || frame.Length - 1 > maxPacketBytes)
            return false;
        packet = [.. frame[1..]];
        return true;
    }
}
