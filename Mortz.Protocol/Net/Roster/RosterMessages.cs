using Mortz.Core.Match.Teams;

namespace Mortz.Protocol.Net.Roster;

/// <summary>Throws for invalid peer IDs or slots, dropping malformed messages during decode.</summary>
[NetRow]
public readonly partial record struct RosterEntry
{
    public RosterEntry(int peerId, string name, Team? team, byte slot, PlayerAppearance appearance = default)
    {
        if (peerId <= 0)
            throw new ArgumentOutOfRangeException(nameof(peerId));
        if (!NetSlot.TryFrom(slot, out _))
            throw new ArgumentOutOfRangeException(nameof(slot));
        PeerId = peerId;
        Name = name;
        Team = team;
        Slot = slot;
        Appearance = appearance;
    }

    public int PeerId { get; }
    public string Name { get; }
    public Team? Team { get; }
    public byte Slot { get; }
    public PlayerAppearance Appearance { get; }
}

/// <summary>Sent at match start and after each in-game join or leave.</summary>
[NetMessage(NetChannel.RELIABLE, NetDirection.SERVER_TO_CLIENT)]
public readonly partial record struct RosterMsg(RosterEntry[] Entries, int Revision = 0, int MatchGeneration = 0);

[NetMessage(NetChannel.RELIABLE, NetDirection.CLIENT_TO_SERVER)]
public readonly partial record struct TeamJoinRequestMsg(byte Team);

/// <summary>Repeating an offer cancels it; a matching offer from the target completes the swap.</summary>
[NetMessage(NetChannel.RELIABLE, NetDirection.CLIENT_TO_SERVER)]
public readonly partial record struct TeamSwapRequestMsg(int TargetPeerId);
