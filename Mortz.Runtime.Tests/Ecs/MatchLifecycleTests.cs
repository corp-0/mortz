using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Teams;
using Mortz.Core.Systems.Server.Match;
using Xunit;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class MatchLifecycleTests : IDisposable
{
    private readonly TestWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public void TheMatchWaitsForEveryLobbyPlayerToLoad()
    {
        _world.Session();
        (Entity alice, Entity bob) = StartMatch();
        Entity match = _world.FindMatch()!.Value;
        Entity late = _world.Connect("late");

        _world.Step(5);
        Assert.Equal(MatchPhaseKind.LOADING, match.Get<MatchPhase>().Kind);
        Assert.False(FindBody(alice).Has<Position>());

        _world.Issue(alice, new Loaded(match.Id));
        Assert.NotNull(_world.Issue(bob, new Loaded(new EntityId(match.Id.Value - 1))));
        _world.Step();
        Assert.Equal(MatchPhaseKind.LOADING, match.Get<MatchPhase>().Kind);

        _world.Issue(bob, new Loaded(match.Id));
        _world.Step();
        Assert.Equal(MatchPhaseKind.PLAYING, match.Get<MatchPhase>().Kind);
        _world.Step();
        Assert.True(FindBody(alice).Has<Position>());
        Assert.True(late.Has<Loading>());
    }

    [Fact]
    public void LosingAPendingLoaderReleasesTheOthers()
    {
        _world.Session();
        (Entity alice, Entity bob) = StartMatch();
        Entity match = _world.FindMatch()!.Value;
        _world.Issue(alice, new Loaded(match.Id));

        _world.Disconnect(bob);
        _world.Step();
        Assert.Equal(MatchPhaseKind.PLAYING, match.Get<MatchPhase>().Kind);
    }

    [Fact]
    public void LosingEveryLoaderReturnsToTheLobby()
    {
        _world.Session();
        (Entity alice, Entity bob) = StartMatch();

        _world.Disconnect(alice);
        _world.Disconnect(bob);
        _world.Step();

        Assert.Null(_world.FindMatch());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALateJoinerPlaysOnTheSmallestTeamOrSpectates(bool joinInProgress)
    {
        _world.Session(new MatchConfig { Rules = new ModeRules { Teams = true } }, joinInProgress: joinInProgress);
        StartMatch();
        _world.LoadAll();
        _world.Step();
        Entity late = _world.Connect("late");
        _world.Step();

        _world.LoadAll();
        _world.Step();

        Assert.Equal(joinInProgress, late.Body is not null);
        Assert.Equal(!joinInProgress, late.Has<Spectator>());
        if (joinInProgress)
            Assert.Equal(Team.BLUE, late.GetTarget<Squad>().Get<TeamSide>().Value);
    }

    [Fact]
    public void AnEmptyMatchReturnsToTheLobbyAfterTenSeconds()
    {
        _world.Session(joinInProgress: false);
        (Entity alice, Entity bob) = StartMatch();
        _world.LoadAll();
        _world.Step();
        _world.Disconnect(alice);
        _world.Disconnect(bob);
        _world.Step(EmptyMatchSystem.TIMEOUT_TICKS / 2);

        Entity spectator = _world.Connect("spectator");
        _world.Step();
        _world.LoadAll();
        _world.Step(EmptyMatchSystem.TIMEOUT_TICKS / 2 - 1);
        Assert.NotNull(_world.FindMatch());

        _world.Step();
        Assert.Null(_world.FindMatch());
        Assert.False(spectator.Has<Spectator>());
    }

    [Fact]
    public void ASeatedJoinerHoldsOffTheEmptyMatchTimeoutAndRestartsItOnLeaving()
    {
        _world.Session();
        (Entity alice, Entity bob) = StartMatch();
        _world.LoadAll();
        _world.Step();
        _world.Disconnect(alice);
        _world.Disconnect(bob);
        _world.Step(EmptyMatchSystem.TIMEOUT_TICKS / 2);

        Entity carol = _world.Connect("carol");
        _world.Step();
        _world.LoadAll();
        _world.Step(EmptyMatchSystem.TIMEOUT_TICKS);
        Assert.NotNull(_world.FindMatch());

        _world.Disconnect(carol);
        _world.Step(EmptyMatchSystem.TIMEOUT_TICKS);
        Assert.NotNull(_world.FindMatch());
        _world.Step();
        Assert.Null(_world.FindMatch());
    }

    [Fact]
    public void LoadersNeverEnterAMatchInItsVictoryLapAndWaitForTheLobby()
    {
        const int LAP_TICKS = 3;
        MatchConfig timed = new() { Rules = new ModeRules { EndCondition = new TimeLimitRules { Seconds = 1 } } };
        _world.Session(timed, victoryLapTicks: LAP_TICKS);
        (Entity alice, Entity _) = StartMatch();
        _world.LoadAll();
        _world.Step();
        Entity loader = _world.Connect("loader");
        _world.Step();
        Assert.True(loader.Has<Loading>());

        FindBody(alice).Set(new Kills(1));
        PlayToVictory();
        Entity waiter = _world.Connect("waiter");
        _world.Step();
        Assert.False(loader.Has<Loading>());
        Assert.False(waiter.Has<Loading>());
        Assert.NotNull(_world.Issue(loader, new Loaded(_world.FindMatch()!.Value.Id)));
        Assert.Null(loader.Body);

        _world.Step(LAP_TICKS - 2);
        Assert.NotNull(_world.FindMatch());
        _world.Step();
        Assert.Null(_world.FindMatch());
        Assert.Equal(4, _world.World.Query<PlayerName>().Count);
    }

    [Fact]
    public void AnAdminEndsTheMatchBackToAFreshLobby()
    {
        _world.Session(new MatchConfig { Rules = new ModeRules { Teams = true } }, joinInProgress: false);
        (Entity alice, Entity bob) = StartMatch();
        _world.LoadAll();
        _world.Step();
        Entity spectator = _world.Connect("spectator");
        _world.Step();
        _world.LoadAll();
        _world.Step();

        Assert.NotNull(_world.Issue(bob, new EndMatch()));
        Assert.Equal(MatchPhaseKind.PLAYING, _world.FindMatch()!.Value.Get<MatchPhase>().Kind);

        alice.Set(new Admin());
        Assert.Null(_world.Issue(alice, new EndMatch()));
        (Entity stopped, MatchStopped _) = Assert.Single(_world.ListHappenings<MatchStopped>());
        Assert.Equal(alice, stopped.FindTarget<Actor>());
        _world.Step();

        Assert.Null(_world.FindMatch());
        Assert.Empty(_world.World.Relations<Owner>());
        Assert.False(alice.Has<Ready>());
        Assert.False(spectator.Has<Spectator>());
        Assert.Equal<Team?>([Team.BLUE, Team.RED, Team.BLUE],
            [alice.GetTarget<Squad>().Get<TeamSide>().Value, bob.GetTarget<Squad>().Get<TeamSide>().Value, spectator.GetTarget<Squad>().Get<TeamSide>().Value]);
        Assert.NotNull(_world.Issue(alice, new EndMatch()));

        foreach (Entity player in new[] { alice, bob, spectator })
        {
            _world.Issue(player, new SetReady(true));
        }

        _world.Step();
        Assert.NotNull(_world.FindMatch());
        Assert.Equal(3, _world.World.Relations<Owner>().Count);
    }

    private (Entity, Entity) StartMatch()
    {
        Entity alice = _world.Connect("alice");
        Entity bob = _world.Connect("bob");
        _world.Step();
        _world.Issue(alice, new SetReady(true));
        _world.Issue(bob, new SetReady(true));
        _world.Step();
        Assert.NotNull(_world.FindMatch());
        return (alice, bob);
    }

    private void PlayToVictory()
    {
        Entity match = _world.FindMatch()!.Value;
        while (match.Get<MatchPhase>().Kind == MatchPhaseKind.PLAYING)
        {
            _world.Step();
        }
    }

    private static Entity FindBody(Entity player) => player.GetTargetedBy<Owner>();
}
