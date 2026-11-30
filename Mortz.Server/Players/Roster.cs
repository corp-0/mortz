using System.Collections;
using Mortz.Core.Identity;
using Mortz.Core.Sim;
using Mortz.Protocol.Net.Names;

namespace Mortz.Server.Players;

/// <summary>Everyone currently admitted, in ascending peer id. The one place a
/// identity is decided, so whoever holds a Player holds its name and appearance.</summary>
public sealed class Roster : IReadOnlyCollection<Player>
{
    private readonly SortedDictionary<int, Player> _players = [];

    public int Count => _players.Count;

    public Player? Find(int peerId) =>
        _players.GetValueOrDefault(peerId);

    public IEnumerator<Player> GetEnumerator() => _players.Values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public Player Join(int peerId, string requestedName, byte helmetStyle = 0, byte bodyStyle = 0,
        byte armorColor = 0, VerifiedAccount? account = null)
    {
        if (helmetStyle >= SimConfig.APPEARANCE_STYLE_COUNT)
            throw new ArgumentOutOfRangeException(nameof(helmetStyle));
        if (bodyStyle >= SimConfig.APPEARANCE_STYLE_COUNT)
            throw new ArgumentOutOfRangeException(nameof(bodyStyle));
        if (armorColor >= ArmorColorStates.Count)
            throw new ArgumentOutOfRangeException(nameof(armorColor));
        string sanitized = PlayerNameSanitizer.Sanitize(requestedName);
        string name = sanitized.Length > 0 ? sanitized : $"Player {peerId}";
        Player player = new(peerId, name, helmetStyle, bodyStyle, armorColor, account);
        _players[peerId] = player;
        return player;
    }

    public Player? Leave(int peerId) =>
        _players.Remove(peerId, out Player? player) ? player : null;
}
