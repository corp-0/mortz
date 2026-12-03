using System.Net;
using Mortz.Protocol.Net.Stats;

namespace Mortz.Server.Host;

public interface IHostTransport
{
    void SendFrame(int peerId, byte[] frame, bool isReliable);

    void Disconnect(int peerId, string reason);

    PeerPing[] PeerPings();

    IPAddress? FindRemoteAddress(int peerId);

    WireStats PopWireStats();
}
