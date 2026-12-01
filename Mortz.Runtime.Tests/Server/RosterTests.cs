using Mortz.Server.Players;
using Xunit;

namespace Mortz.Runtime.Tests.Server;

public class RosterTests
{
    [Fact]
    public void IterationIsAscendingPeerIdRegardlessOfJoinOrder()
    {
        Roster roster = new();
        roster.Add(new Player(9, "nine"));
        roster.Add(new Player(2, "two"));
        roster.Add(new Player(5, "five"));

        Assert.Equal([2, 5, 9], roster.Select(player => player.PeerId).ToArray());
    }

    [Fact]
    public void FindReturnsTheSamePlayerAndNullForAStranger()
    {
        Roster roster = new();
        Player joined = new(4, "four");
        roster.Add(joined);

        Assert.Same(joined, roster.Find(4));
        Assert.Null(roster.Find(5));
    }

    [Fact]
    public void LeavingRemovesThePlayerAndReturnsThemOnce()
    {
        Roster roster = new();
        Player joined = new(4, "four");
        roster.Add(joined);

        Assert.Same(joined, roster.Leave(4));
        Assert.Null(roster.Leave(4));
        Assert.Null(roster.Find(4));
        Assert.Empty(roster);
    }

    [Fact]
    public void AddingTwiceOnOnePeerReplacesTheEntry()
    {
        Roster roster = new();
        roster.Add(new Player(4, "four"));
        Player second = new(4, "again");
        roster.Add(second);

        Assert.Same(second, Assert.Single(roster));
    }
}
