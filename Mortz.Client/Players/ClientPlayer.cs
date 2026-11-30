using Mortz.Core.Match.Teams;
using Mortz.Core.Sim;
using Mortz.Protocol.Net.Lobby;
using Mortz.Protocol.Net.Roster;

namespace Mortz.Client.Players;

/// <summary>One player this client has heard of, from any stream.</summary>
public sealed class ClientPlayer(
    int peerId,
    PlayerStats? matchBaseStats)
{
    public int PeerId { get; } = peerId;

    public ClientMatchPlayer? Match { get; private set; } =
        matchBaseStats == null ? null : new ClientMatchPlayer(matchBaseStats);

    private readonly record struct Identity(string Name, Team? Team, byte HelmetStyle, byte BodyStyle, byte ArmorColor, bool Ready);

    private Identity _identity = new(UnknownName(peerId), null, 0, 0, 0, false);

    /// <summary>Placeholder until the first broadcast lands, deliberately
    /// unlike a real name so a lookup race cannot pass for one.</summary>
    public string Name => _identity.Name;

    /// <summary>Null when teams are off or no broadcast assigned one yet.</summary>
    public Team? Team => _identity.Team;

    public byte HelmetStyle => _identity.HelmetStyle;
    public byte BodyStyle => _identity.BodyStyle;
    public byte ArmorColor => _identity.ArmorColor;

    public bool Ready => _identity.Ready;

    public bool IsTyping { get; private set; }

    /// <summary>False between first reference by a faster stream and the
    /// broadcast that names this player.</summary>
    public bool Known { get; private set; }

    public bool Apply(LobbyMember member) => Confirm(_identity with
    {
        Name = member.Name,
        Team = member.Team,
        Ready = member.Ready,
    });

    public bool Apply(RosterEntry entry) => Confirm(_identity with
    {
        Name = entry.Name,
        Team = entry.Team,
        HelmetStyle = entry.HelmetStyle,
        BodyStyle = entry.BodyStyle,
        ArmorColor = entry.ArmorColor,
    });

    internal void ApplyTyping(bool isTyping) => IsTyping = isTyping;

    private bool Confirm(Identity next)
    {
        bool changed = !Known || next != _identity;
        Known = true;
        _identity = next;
        return changed;
    }

    public void OpenMatch(PlayerStats baseStats)
    {
        Match = new ClientMatchPlayer(baseStats);
    }

    public void CloseMatch()
    {
        Match = null;
    }

    public static string UnknownName(int peerId) => $"<unknown {peerId}>";
}
