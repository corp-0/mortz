using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Objectives;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Match.Teams;
using Mortz.Core.Sim;
using Mortz.Core.Sim.Modifiers;
using Mortz.Runtime.Tests.Core;
using Xunit;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class ObjectiveTests : IDisposable
{
    private static readonly Vec2 _leftZone = new(50, TestWorlds.FLOOR_Y);
    private static readonly Vec2 _rightZone = new(310, TestWorlds.FLOOR_Y);
    private static readonly Vec2 _outside = new(200, TestWorlds.FLOOR_Y);

    private readonly TestWorld _world = new();

    public static MatchConfig Config() => new()
    {
        Rules = new ModeRules
        {
            Teams = true,
            Objective = new DeadlockObjectiveRules { CaptureSpeed = 100, DecaySpeed = 100, AbsenceDelay = 0 },
            EndCondition = new NoEndConditionRules(),
            Respawn = new FixedRespawnRules { Delay = 0 },
            SpawnImmunity = 0,
            SuicidePenalty = SuicidePenalty.REWARD_CLOSEST_ENEMY,
        },
    };

    public static MapZones Zones() => new([
        new MapZone("left", ["control"], ZoneShape.Rect(20, 200, 80, 50), null),
        new MapZone("left overlap", ["control"], ZoneShape.Rect(30, 210, 50, 40), null),
        new MapZone("right", ["control"], ZoneShape.Rect(280, 200, 80, 50), null),
        new MapZone("unrelated", [], ZoneShape.Rect(150, 200, 80, 50), null),
    ]);

    public void Dispose() => _world.Dispose();

    [Fact]
    public void SeparateZonesShareOneBarAndExtraPlayersDoNotSpeedItUp()
    {
        (Entity blue, Entity red) = Start(Config());
        Entity secondBlue = _world.Join(Team.BLUE);
        _world.Teleport(blue, _leftZone);
        _world.Teleport(red, _rightZone);
        _world.Teleport(secondBlue, _leftZone with { X = 60 });

        _world.Step();
        Assert.Equal(100, Progress(Team.BLUE));
        Assert.Equal(100, Progress(Team.RED));
        Assert.True(Tally(Team.BLUE).Has<Occupying>());

        _world.Step(29);
        Assert.Equal(3000, Progress(Team.BLUE));
        Assert.Equal(3000, Progress(Team.RED));
        Assert.False((_world.FindMatch()!.Value).FindTarget<Winner>() is not null);
    }

    [Fact]
    public void TheBodyCenterDecidesOccupancy()
    {
        (Entity blue, Entity red) = Start(Config());
        _world.Teleport(blue, _leftZone);
        _world.Teleport(red, _outside);
        _world.Step();
        Assert.True(Tally(Team.BLUE).Has<Occupying>());

        _world.Teleport(blue, _leftZone with { Y = 150 });
        _world.Step();
        Assert.False(Tally(Team.BLUE).Has<Occupying>());
    }

    [Theory]
    [InlineData("leave")]
    [InlineData("disconnect")]
    [InlineData("death")]
    public void LosingTheLastOccupantStartsTheSameAbsenceGrace(string cause)
    {
        MatchConfig config = Config();
        ((DeadlockObjectiveRules)config.Rules.Objective).AbsenceDelay = 2f / SimConfig.TICK_RATE;
        config.Rules.Respawn = new NoRespawnRules();
        (Entity blue, Entity red) = Start(config);
        _world.Teleport(blue, _leftZone);
        _world.Teleport(red, _outside);
        _world.Step(3);
        if (cause == "leave")
            _world.Teleport(blue, _outside);
        if (cause == "disconnect")
            _world.Disconnect(blue.FindTarget<Owner>()!.Value);
        if (cause == "death")
            blue.Set(new Health(0));

        _world.Step();
        Assert.False(Tally(Team.BLUE).Has<Occupying>());
        Assert.Equal(300, Progress(Team.BLUE));
        _world.Step();
        Assert.Equal(300, Progress(Team.BLUE));
        _world.Step();
        Assert.Equal(200, Progress(Team.BLUE));
        Assert.True(Tally(Team.BLUE).Has<Decaying>());
    }

    [Fact]
    public void ACaptureWinsOverKillsAndADefenderDyingOnThatTickCannotContest()
    {
        (Entity blue, Entity red) = Start(Config());
        Tally(Team.RED).Set(new Kills(3));
        _world.Teleport(blue, _leftZone);
        _world.Teleport(red, _outside);
        _world.Step(DeadlockObjective.CAPACITY / 100 - 1);
        Entity match = _world.FindMatch()!.Value;
        Assert.False((match).FindTarget<Winner>() is not null);

        _world.Teleport(red, _rightZone);
        red.Set(new Health(0));
        _world.Step();

        Assert.False(Tally(Team.RED).Has<Occupying>());
        Assert.Equal(Team.BLUE, match.FindTarget<Winner>()!.Value.Get<TeamSide>().Value);
        Assert.Null(match.FindTargetedBy<FinalBlow>());
        Assert.Equal(MatchPhaseKind.VICTORY_LAP, match.Get<MatchPhase>().Kind);
    }

    private (Entity Blue, Entity Red) Start(MatchConfig config)
    {
        _world.Match(config, TestWorlds.Flat(), zones: Zones());
        return (_world.Join(Team.BLUE), _world.Join(Team.RED));
    }

    private Entity Tally(Team team) => _world.Side(team);

    private decimal Progress(Team team) => Tally(team).Get<CaptureProgress>().Value;
}
