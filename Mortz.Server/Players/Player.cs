using Mortz.Core.Identity;
using Mortz.Protocol.Net.Roster;

namespace Mortz.Server.Players;

/// <summary>One admitted connection's identity.</summary>
public sealed class Player(
    int peerId,
    string name,
    PlayerAppearance appearance = default,
    VerifiedAccount? account = null)
{
    public int PeerId { get; } = peerId;

    public string Name { get; } = name;

    public PlayerAppearance Appearance { get; } = appearance;

    public VerifiedAccount? Account { get; } = account;
}
