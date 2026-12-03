using Mortz.Core.Sim;
using Mortz.Protocol.Input;
using Mortz.Protocol.Net;
using Xunit;

namespace Mortz.Runtime.Tests.Core.Input;

public class InputPacketTests
{
    [Fact]
    public void RoundTrips_ConsecutiveInputs()
    {
        (int Seq, PlayerInput Input)[] inputs =
        [
            (10, new PlayerInput(InputButtons.LEFT)),
            (11, new PlayerInput(InputButtons.LEFT | InputButtons.JUMP)),
            (12, new PlayerInput(InputButtons.RIGHT)),
        ];

        List<(int Seq, PlayerInput Input)> decoded = InputPacket.Decode(InputPacket.Encode(inputs));

        Assert.Equal([
            (10, new PlayerInput(InputButtons.LEFT)),
            (11, new PlayerInput(InputButtons.LEFT | InputButtons.JUMP)),
            (12, new PlayerInput(InputButtons.RIGHT)),
        ], decoded);
        Assert.True(InputPacket.TryDecode(InputPacket.Encode(inputs), out _));
        Assert.Equal(15, InputPacket.Encode(inputs).Length); // generation + 1-byte seq + count + inputs
    }

    [Fact]
    public void EmptyPacket_DecodesToNothing()
    {
        Assert.Empty(InputPacket.Decode(InputPacket.Encode([])));
        Assert.False(InputPacket.TryDecode([], out _));
    }

    [Fact]
    public void TryDecode_RejectsEveryTruncationAndTrailingBytes()
    {
        byte[] valid = InputPacket.Encode([
            (8, new PlayerInput(InputButtons.LEFT, 1)),
            (9, new PlayerInput(InputButtons.FIRE | InputButtons.PARRY, 255)),
        ]);
        for (int length = 0; length < valid.Length; length++)
        {
            Assert.False(InputPacket.TryDecode(valid.AsSpan(0, length), out _));
        }
        Assert.False(InputPacket.TryDecode([.. valid, 0xA5], out _));
    }

    [Fact]
    public void TryDecode_RejectsZeroExcessiveCountsAndUndefinedButtons()
    {
        byte[] zeroCount = [0, 0, 0, 0, 0, 0];
        Assert.False(InputPacket.TryDecode(zeroCount, out _));

        byte[] excessive = new byte[6 + (NetConfig.INPUT_REDUNDANCY + 1) * 3];
        excessive[5] = NetConfig.INPUT_REDUNDANCY + 1;
        Assert.False(InputPacket.TryDecode(excessive, out _));

        byte[] undefined = InputPacket.Encode([(1, new PlayerInput(InputButtons.LEFT))]);
        undefined[6] = 0;
        undefined[7] = 0x80;
        Assert.False(InputPacket.TryDecode(undefined, out _));
    }

    [Fact]
    public void SequenceVarint_RoundTripsFullIntRangeAndRejectsOverflow()
    {
        foreach (int seq in new[] { 0, 127, 128, 16_384, int.MaxValue, int.MinValue, -1 })
        {
            byte[] packet = InputPacket.Encode([(seq, new PlayerInput(InputButtons.LEFT))]);
            Assert.True(InputPacket.TryDecode(packet, out List<(int Seq, PlayerInput Input)> decoded));
            Assert.Equal(seq, decoded[0].Seq);
        }
        Assert.False(InputPacket.TryDecode([0, 0, 0, 0, 0x80, 0x80, 0x80, 0x80, 0x10, 1, 0, 0, 0], out _));
        Assert.False(InputPacket.TryDecode([0, 0, 0, 0, 0x80, 0x00, 1, 1, 0, 0], out _));
    }

    [Fact]
    public void TransportSizeLimitFitsTheLargestValidInputPacket()
    {
        (int, PlayerInput)[] inputs = Enumerable.Range(0, NetConfig.INPUT_REDUNDANCY)
            .Select(index => (index - NetConfig.INPUT_REDUNDANCY, new PlayerInput(InputButtons.RIGHT)))
            .ToArray();
        byte[] packet = InputPacket.Encode(inputs, int.MinValue);

        Assert.Equal(InputPacket.MAX_PACKET_BYTES, packet.Length);
        Assert.True(InputPacket.TryDecode(packet, out _));
        Assert.False(InputPacket.TryDecode([.. packet, 0], out _));
    }

    [Fact]
    public void TryDecode_RandomPacketsNeverThrow()
    {
        var random = new Random(912_771);
        for (int i = 0; i < 10_000; i++)
        {
            byte[] data = new byte[random.Next(0, 129)];
            random.NextBytes(data);
            Exception? error = Record.Exception(() => InputPacket.TryDecode(data, out _));
            Assert.Null(error);
        }
    }
}
