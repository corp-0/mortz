using System.Collections;

namespace Mortz.Server.Players;

/// <summary>Everyone currently admitted, in ascending peer id.</summary>
public sealed class Roster : IReadOnlyCollection<Player>
{
    private readonly SortedDictionary<int, Player> _players = [];

    public int Count => _players.Count;

    public Player? Find(int peerId) =>
        _players.GetValueOrDefault(peerId);

    public IEnumerator<Player> GetEnumerator() => _players.Values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public void Add(Player player) => _players[player.PeerId] = player;

    public Player? Leave(int peerId) =>
        _players.Remove(peerId, out Player? player) ? player : null;
}
