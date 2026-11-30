using Mortz.Core.Identity;

namespace Mortz.Server.Players;

/// <summary>One admitted connection's identity.</summary>
public sealed class Player(
    int peerId,
    string name,
    byte helmetStyle = 0,
    byte bodyStyle = 0,
    byte armorColor = 0,
    VerifiedAccount? account = null)
{
    public int PeerId { get; } = peerId;

    public string Name { get; } = name;

    public byte HelmetStyle { get; } = helmetStyle;
    public byte BodyStyle { get; } = bodyStyle;
    public byte ArmorColor { get; } = armorColor;

    public VerifiedAccount? Account { get; } = account;
}
