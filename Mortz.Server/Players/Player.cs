using Mortz.Core.Components;
using Mortz.Core.Identity;

namespace Mortz.Server.Players;

/// <summary>One admitted connection's identity.</summary>
public sealed class Player(
    int peerId,
    string name,
    Appearance appearance = default,
    VerifiedAccount? account = null)
{
    public int PeerId { get; } = peerId;

    public string Name { get; } = name;

    public Appearance Appearance { get; } = appearance;

    public VerifiedAccount? Account { get; } = account;
}
