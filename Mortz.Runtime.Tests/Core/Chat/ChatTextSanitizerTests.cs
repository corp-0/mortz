using System.Text;
using Mortz.Core.Chat;
using Mortz.Protocol.Net;
using Xunit;

namespace Mortz.Runtime.Tests.Core.Chat;

public class ChatTextSanitizerTests
{
    [Fact]
    public void Text_RemovesUnsafeRunesAndPreservesUnicode()
    {
        Assert.True(ChatTextSanitizer.TrySanitize("  hello\r\n\u202E🙂  ",
            out string text, out ChatRejectReason reason));
        Assert.Equal(ChatRejectReason.NONE, reason);
        Assert.Equal("hello🙂", text);
    }

    [Fact]
    public void Text_RejectsEmptyCommandsAndUtf8OversizeWithoutSplittingRunes()
    {
        Assert.False(ChatTextSanitizer.TrySanitize("\r\n\u202E", out _, out ChatRejectReason empty));
        Assert.Equal(ChatRejectReason.EMPTY, empty);
        Assert.False(ChatTextSanitizer.TrySanitize("/admin secret", out _, out ChatRejectReason command));
        Assert.Equal(ChatRejectReason.COMMAND, command);

        string exact = string.Concat(Enumerable.Repeat("🙂", NetConfig.MAX_CHAT_BYTES / 4));
        Assert.True(ChatTextSanitizer.TrySanitize(exact, out string accepted, out _));
        Assert.Equal(NetConfig.MAX_CHAT_BYTES, Encoding.UTF8.GetByteCount(accepted));
        Assert.False(ChatTextSanitizer.TrySanitize(exact + "🙂", out _, out ChatRejectReason tooLong));
        Assert.Equal(ChatRejectReason.TOO_LONG, tooLong);
    }
}
