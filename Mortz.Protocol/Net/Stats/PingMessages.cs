namespace Mortz.Protocol.Net.Stats;

public readonly record struct PeerPing(int PeerId, int PingMs);
