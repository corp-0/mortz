using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Teams;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Server.Match;
using Mortz.Core.Systems.Server.Presence;
using Mortz.Runtime.Tests.Core;
using Xunit;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class EndingTests : IDisposable
{
    private readonly TestWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheFirstDecisiveDeathWinsAndLaterDeathsOnThatTickStillScore(bool finalReplay)
    {
        MatchConfig config = Rules(new ScoreTargetRules { Target = 1 });
        config.Rules.FinalReplay = finalReplay;
        Entity[] bodies = Seat(config, 3);
        Entity blast = _world.Blast();

        _world.Kill(bodies[1], PlayerOf(bodies[0]), blast);
        _world.Kill(bodies[2], PlayerOf(bodies[1]));
        _world.Judge();

        Entity match = _world.FindMatch()!.Value;
        Assert.Equal(PlayerOf(bodies[0]), match.FindTarget<Winner>());
        Assert.Equal(1, (bodies[1]).Find<Kills>()?.Value ?? 0);
        Assert.Equal(1, (bodies[2]).Find<DeathCount>()?.Value ?? 0);
        Assert.False(match.Has<OnMatchPoint>());
        Assert.Equal(MatchPhaseKind.VICTORY_LAP, match.Get<MatchPhase>().Kind);
        if (!finalReplay)
        {
            Assert.Null(match.FindTargetedBy<FinalBlow>());
            return;
        }

        Entity finalBlow = match.FindTargetedBy<FinalBlow>()!.Value;
        Assert.Equal(PlayerOf(bodies[1]), finalBlow.FindTarget<Victim>());
        Assert.False(finalBlow.Has<Transient>());
        Assert.False(blast.Has<Transient>());
    }

    [Fact]
    public void TheTimerDecidesOnTheScoresBeforeTheTickAndEveryDeathOnThatTickStillCounts()
    {
        Entity[] bodies = Seat(TimedDeathRules(), 3);
        _world.Kill(bodies[1]);
        _world.Kill(bodies[2]);
        _world.Judge();
        _world.NextFrame();
        Revive(bodies[1]);
        _world.Kill(bodies[1]);
        _world.Judge();

        AdvanceToDeadline();
        Revive(bodies[2]);
        _world.Kill(bodies[0]);
        _world.Kill(bodies[2]);
        _world.Judge();

        Entity match = _world.FindMatch()!.Value;
        Assert.Equal(PlayerOf(bodies[0]), match.FindTarget<Winner>());
        Assert.Equal([1, 2, 2], [.. bodies.Select(body => body.Find<DeathCount>()?.Value ?? 0)]);
        Assert.Null(match.FindTargetedBy<FinalBlow>());
    }

    [Theory]
    [InlineData(true, ScoreMetric.KILLS)]
    [InlineData(false, ScoreMetric.KILLS)]
    [InlineData(true, ScoreMetric.DEATHS)]
    public void ATiedTimeLimitPlaysOnAndTheKillThatBreaksItIsReplayed(bool finalReplay, ScoreMetric metric)
    {
        MatchConfig config = Rules(new TimeLimitRules { Seconds = 1 });
        config.Rules.FinalReplay = finalReplay;
        config.Rules.Score = metric;
        Entity[] bodies = Seat(config, 2);
        AdvanceToDeadline();
        _world.Judge();
        Entity match = _world.FindMatch()!.Value;
        Assert.False((match).FindTarget<Winner>() is not null);

        _world.NextFrame();
        _world.Kill(bodies[1], PlayerOf(bodies[0]));
        _world.Judge();

        Assert.Equal(PlayerOf(bodies[0]), match.FindTarget<Winner>());
        Assert.Equal(finalReplay, match.FindTargetedBy<FinalBlow>() is not null);
    }

    [Fact]
    public void AnEmptyTeamCannotWinWithZeroDeaths()
    {
        MatchConfig config = TimedDeathRules();
        config.Rules.Teams = true;
        Entity[] bodies = Seat(config, 2, Team.BLUE, Team.RED);
        PlayerOf(bodies[1]).Set(new Leaving());
        _world.Run<DepartureSystem>();
        _world.Kill(bodies[0]);
        _world.Judge();

        AdvanceToDeadline();
        _world.Judge();

        Assert.Equal(Team.BLUE, _world.FindMatch()!.Value.FindTarget<Winner>()!.Value.Get<TeamSide>().Value);
    }

    [Fact]
    public void MatchPointIsCalledOneKillFromTheTargetAndDroppedOnceDecided()
    {
        Entity[] bodies = Seat(Rules(new ScoreTargetRules { Target = 2 }), 2);
        Entity match = _world.FindMatch()!.Value;
        _world.Judge();
        Assert.False(match.Has<OnMatchPoint>());

        _world.Kill(bodies[1], PlayerOf(bodies[0]));
        _world.Judge();
        Assert.Equal(1, match.Get<OnMatchPoint>().Remaining);
        Assert.Equal(PlayerOf(bodies[0]), match.FindTarget<Leader>());

        _world.NextFrame();
        Revive(bodies[1]);
        _world.Kill(bodies[1], PlayerOf(bodies[0]));
        _world.Judge();
        Assert.False(match.Has<OnMatchPoint>());
        Assert.Null(match.FindTarget<Leader>());
    }

    [Fact]
    public void FewestDeathsNeverCallsAMatchPoint()
    {
        MatchConfig config = Rules(new ScoreTargetRules { Target = 2 });
        config.Rules.Score = ScoreMetric.DEATHS;
        Entity[] bodies = Seat(config, 2);

        _world.Kill(bodies[1]);
        _world.Judge();

        Assert.False(_world.FindMatch()!.Value.Has<OnMatchPoint>());
    }

    [Fact]
    public void TheWinnersStillSeatedTakeAWinAndTheLapFreezesTheWorldThenReturnsToTheLobby()
    {
        const int LAP_TICKS = 30;
        MatchConfig config = Rules(new TimeLimitRules { Seconds = 1 });
        config.Rules.Teams = true;
        _world.Session(config, victoryLapTicks: LAP_TICKS);
        Entity[] players = [_world.Connect("a"), _world.Connect("b"), _world.Connect("c")];
        _world.Step();
        foreach (Entity player in players)
        {
            _world.Issue(player, new SetReady(true));
        }

        _world.Step();
        _world.LoadAll();
        _world.Step();
        Entity match = _world.FindMatch()!.Value;
        _world.Side(Team.BLUE).Set(new Kills(1));
        _world.Disconnect(players[2]);
        _world.Step(SimConfig.TICK_RATE - 1);
        Assert.Equal(MatchPhaseKind.PLAYING, match.Get<MatchPhase>().Kind);
        _world.Step();
        Assert.Equal(MatchPhaseKind.VICTORY_LAP, match.Get<MatchPhase>().Kind);
        Assert.Equal([1, 0], [.. players[..2].Select(player => player.Find<Wins>()?.Count ?? 0)]);

        Entity body = players[1].GetTargetedBy<Owner>();
        Vec2 midAir = new(200, 100);
        _world.Teleport(body, midAir);
        _world.Step(LAP_TICKS - 1);
        Assert.Equal(midAir, body.Get<Position>().Value);
        Assert.NotNull(_world.FindMatch());

        _world.Step();
        Assert.Null(_world.FindMatch());
        Assert.Equal(1, players[0].Get<Wins>().Count);
    }

    private Entity[] Seat(MatchConfig config, int count, params Team?[] teams)
    {
        _world.Match(config, TestWorlds.Flat());
        Entity[] bodies = new Entity[count];
        for (int i = 0; i < count; i++)
        {
            Team? team = null;
            if (i < teams.Length)
                team = teams[i];
            bodies[i] = _world.Join(team);
        }

        return bodies;
    }

    private void AdvanceToDeadline()
    {
        while (_world.Tick < SimConfig.TICK_RATE - 1)
        {
            _world.NextFrame();
        }

        _world.NextFrame();
    }

    private void Revive(Entity body)
    {
        body.Set(new SpawnRequested());
        _world.Run<SpawnSystem>();
    }

    private static Entity PlayerOf(Entity body) => body.FindTarget<Owner>()!.Value;

    private static MatchConfig Rules(EndConditionRules end) => new()
    {
        Rules = new ModeRules { EndCondition = end, SpawnImmunity = 0 },
    };

    private static MatchConfig TimedDeathRules()
    {
        MatchConfig config = Rules(new TimeLimitRules { Seconds = 1 });
        config.Rules.Score = ScoreMetric.DEATHS;
        return config;
    }
}
