using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Teams;
using Xunit;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class LobbyTests : IDisposable
{
    private readonly TestWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public void TheMatchStartsOnlyOnceEveryConnectedPlayerIsReady()
    {
        _world.Session();
        _world.Step();
        Assert.Null(_world.FindMatch());

        Entity alice = _world.Connect("alice");
        Entity bob = _world.Connect("bob");
        _world.Step();
        _world.Issue(alice, new SetReady(true));
        _world.Step();
        Assert.Null(_world.FindMatch());

        _world.Issue(bob, new SetReady(true));
        _world.Issue(bob, new SetReady(false));
        _world.Step();
        Assert.Null(_world.FindMatch());

        _world.Disconnect(bob);
        _world.Step();
        Assert.NotNull(_world.FindMatch());
    }

    [Fact]
    public void JoinersLandOnTheSmallestTeamAndLeaversReshuffleNobody()
    {
        _world.Session(TeamsConfig());
        Entity[] players = Connect("1", "2", "3");
        _world.Step();

        _world.Disconnect(players[0]);
        _world.Step();
        Entity fourth = _world.Connect("4");
        _world.Step();
        Entity fifth = _world.Connect("5");
        _world.Step();

        Assert.Equal<Team?>([Team.RED, Team.BLUE, Team.BLUE, Team.RED],
            TeamsOf(players[1], players[2], fourth, fifth));
    }

    [Fact]
    public void TheTeamsRuleDealsEveryoneOutBalancedAndClearsThemWhenOff()
    {
        Entity session = _world.Session();
        Entity[] players = Connect("1", "2", "3");
        Entity admin = players[0];
        admin.Set(new Admin());
        _world.Issue(players[1], new SetReady(true));
        _world.Step();

        Assert.Null(_world.Issue(admin, new EditRules([.. TeamsConfig().ToBytes()])));
        _world.Step();
        Assert.Equal<Team?>([Team.BLUE, Team.RED, Team.BLUE], TeamsOf(players));

        Assert.Null(_world.Issue(admin, new EditRules([.. new MatchConfig().ToBytes()])));
        _world.Step();
        Assert.Equal<Team?>([null, null, null], TeamsOf(players));
        Assert.True(players[1].Has<Ready>());
        Assert.False(session.Get<ModeRulesSetting>().Value.Teams);
    }

    [Fact]
    public void PlayersJumpOnlyToTeamsWithAFreeSlot()
    {
        _world.Session(TeamsConfig());
        Entity[] players = Connect("1", "2", "3");
        _world.Step();

        Assert.Null(_world.Issue(players[0], new JoinTeam(_world.Side(Team.RED).Id)));
        Assert.NotNull(_world.Issue(players[2], new JoinTeam(_world.Side(Team.RED).Id)));
        Assert.NotNull(_world.Issue(players[2], new JoinTeam(_world.Side(Team.BLUE).Id)));

        Assert.Equal<Team?>([Team.RED, Team.RED, Team.BLUE], TeamsOf(players));
    }

    [Fact]
    public void TeamJumpsNeedTheTeamsRule()
    {
        _world.Session();
        Entity[] players = Connect("1", "2");
        _world.Step();

        Assert.NotNull(_world.Issue(players[0], new JoinTeam(_world.Side(Team.RED).Id)));
        Assert.Null(TeamsOf(players[0])[0]);
    }

    [Fact]
    public void MutualSwapOffersTradeTeamsAndKeepReadyState()
    {
        _world.Session(TeamsConfig());
        Entity[] players = Connect("1", "2");
        _world.Step();
        _world.Issue(players[0], new SetReady(true));

        Assert.Null(_world.Issue(players[0], new OfferSwap(players[1].Id)));
        Assert.True(players[0].Relates<SwapPartner>(players[1]));
        Assert.Null(_world.Issue(players[1], new OfferSwap(players[0].Id)));

        Assert.Equal<Team?>([Team.RED, Team.BLUE], TeamsOf(players));
        Assert.True(players[0].Has<Ready>());
        Assert.Empty(_world.World.Relations<SwapPartner>());
    }

    [Fact]
    public void RepeatingAnOfferCancelsIt()
    {
        _world.Session(TeamsConfig());
        Entity[] players = Connect("1", "2");
        _world.Step();

        _world.Issue(players[0], new OfferSwap(players[1].Id));
        _world.Issue(players[0], new OfferSwap(players[1].Id));

        Assert.Empty(_world.World.Relations<SwapPartner>());
        Assert.Equal<Team?>([Team.BLUE, Team.RED], TeamsOf(players));
    }

    [Fact]
    public void SwapOffersNeedACrossTeamPair()
    {
        _world.Session(TeamsConfig());
        Entity[] players = Connect("1", "2", "3");
        _world.Step();

        Assert.NotNull(_world.Issue(players[0], new OfferSwap(players[2].Id)));
        Assert.NotNull(_world.Issue(players[0], new OfferSwap(players[0].Id)));
        Assert.NotNull(_world.Issue(players[0], new OfferSwap(new EntityId(999))));
        Assert.Empty(_world.World.Relations<SwapPartner>());
    }

    [Fact]
    public void OffersDieWhenTheirPairStopsSpanningTeams()
    {
        _world.Session(TeamsConfig());
        Entity[] players = Connect("1", "2", "3");
        _world.Step();
        _world.Issue(players[0], new OfferSwap(players[1].Id));
        _world.Issue(players[2], new OfferSwap(players[1].Id));

        Assert.Null(_world.Issue(players[0], new JoinTeam(_world.Side(Team.RED).Id)));
        _world.Step();
        Assert.False(players[0].Relates<SwapPartner>(players[1]));
        Assert.True(players[2].Relates<SwapPartner>(players[1]));

        _world.Disconnect(players[1]);
        _world.Step();
        Assert.Empty(_world.World.Relations<SwapPartner>());
    }

    private Entity[] Connect(params string[] names)
    {
        Entity[] players = new Entity[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            players[i] = _world.Connect(names[i]);
        }

        return players;
    }

    private static Team?[] TeamsOf(params Entity[] players)
    {
        Team?[] teams = new Team?[players.Length];
        for (int i = 0; i < players.Length; i++)
        {
            teams[i] = players[i].FindTarget<Squad>()?.Get<TeamSide>().Value;
        }

        return teams;
    }

    private static MatchConfig TeamsConfig() => new() { Rules = new ModeRules { Teams = true } };
}
