namespace Mortz.Server.Host;

public readonly record struct WireStats(double SentBytes, double RecvBytes, double SentPackets, double RecvPackets);
