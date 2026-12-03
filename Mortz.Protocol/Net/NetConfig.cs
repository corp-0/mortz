using Mortz.Core.Chat;
using Mortz.Core.Sim;

namespace Mortz.Protocol.Net;

public static class NetConfig
{
    public const int SERVER_PEER_ID = 1;
    public const int PROTOCOL_VERSION = 58;

    public const int DEFAULT_PORT = 7777;
    public const uint GAME_APP_ID = 5016960;
    public const int MAX_PLAYERS = SimConfig.MAX_PLAYERS;
    public const int MAX_NAME_LENGTH = 24;
    /// <summary>Stays under ServerQueryProtocol.MAX_TEXT_LENGTH so the browser
    /// never clips a name further.</summary>
    public const int MAX_SERVER_NAME_LENGTH = 40;
    public const int MAX_CHAT_BYTES = ChatLimits.MAX_BYTES;
    public const int MAX_CHAT_HISTORY = 100;

    /// <summary>Hard protocol limits applied before payloads allocate.</summary>
    public const int MAX_MESSAGE_BYTES = 64 * 1024;
    public const int MAX_STRING_BYTES = 4 * 1024;
    public const int MAX_BYTE_ARRAY_BYTES = MAX_MESSAGE_BYTES;

    /// <summary>
    /// The client sends an input packet every N simulation ticks. Redundancy
    /// keeps every tick's input on the wire; batching only cuts the number of
    /// packets, which is what per-packet framing overhead is billed on.
    /// </summary>
    public const int TICKS_PER_INPUT_PACKET = 2;

    /// <summary>
    /// How many of the newest inputs each input packet re-sends. At 4 with
    /// packets every 2 ticks, one lost packet costs nothing.
    /// </summary>
    public const int INPUT_REDUNDANCY = 4;
}
