using Mortz.Core.Sim;
using Mortz.Protocol.Replication;

namespace Mortz.Client.Replication;

public readonly record struct RenderPlayer(PlayerState Simulation, PlayerPresentationState Presentation)
{
    public int PeerId => Simulation.PeerId;
}

public readonly record struct RenderMortar(ushort Id, int OwnerId, bool Deflected, int SpawnSeq,
    Vec2 Position, Vec2 Velocity);
