using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Events;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Match.Teams;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Server.Combat;
using Mortz.Core.Systems.Server.Match;
using Mortz.Core.Systems.Server.Presence;
using Mortz.Runtime.Tests.Core;
using Xunit;
using Death = Mortz.Core.Components.Death;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class ScoringTests : IDisposable
{
    private readonly TestWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public void AKillCreditsTheKillerAndTeamTotalsSurviveLeavers()
    {
        Entity[] bodies = Seat(Rules(teams: true), Team.BLUE, Team.RED, Team.BLUE);

        _world.Kill(bodies[1], PlayerOf(bodies[0]));
        _world.Judge();

        Assert.Equal(1, (bodies[0]).Find<Kills>()?.Value ?? 0);
        Assert.Equal(1, (bodies[1]).Find<DeathCount>()?.Value ?? 0);
        Assert.Equal(1, (Tally(Team.BLUE).Find<Kills>()?.Value ?? 0));
        Assert.Equal(1, (Tally(Team.RED).Find<DeathCount>()?.Value ?? 0));

        PlayerOf(bodies[0]).Set(new Leaving());
        _world.Run<DepartureSystem>();
        Assert.Equal(1, (Tally(Team.BLUE).Find<Kills>()?.Value ?? 0));
    }

    [Fact]
    public void EachDeathIsClassifiedByWhoGetsTheCredit()
    {
        Entity[] bodies = Seat(Rules(teams: true), Team.BLUE, Team.RED, Team.BLUE);
        Entity leaver = PlayerOf(_world.Join(Team.RED));

        Assert.Equal(DeathKind.FALL, Classify(bodies[0], null, isFall: true));
        Assert.Equal(DeathKind.SUICIDE, Classify(bodies[0], PlayerOf(bodies[0])));
        Assert.Equal(DeathKind.TEAM_KILL, Classify(bodies[0], PlayerOf(bodies[2])));
        Assert.Equal(DeathKind.KILL, Classify(bodies[0], PlayerOf(bodies[1])));
        _world.NextFrame();
        Revive(bodies[0]);
        _world.Wound(bodies[0], leaver);
        leaver.Set(new Leaving());
        _world.Run<DepartureSystem>();
        _world.Run<DeathSystem>();
        _world.Judge();
        Assert.Equal(DeathKind.UNCREDITED, _world.ListHappenings<Death>()[^1].Entity.Get<DeathCause>().Kind);
        Assert.Equal(0, (Tally(Team.BLUE).Find<Kills>()?.Value ?? 0));
    }

    [Fact]
    public void UnassignedKillersAreNeverTeammates()
    {
        Entity[] bodies = Seat(Rules(), null, null);

        Assert.Equal(DeathKind.KILL, Classify(bodies[0], PlayerOf(bodies[1])));
    }

    [Theory]
    [InlineData(SuicidePenalty.NONE, 1, 1)]
    [InlineData(SuicidePenalty.KILL_NO_NEGATIVE, 1, 0)]
    [InlineData(SuicidePenalty.KILL_NO_NEGATIVE, 0, 0)]
    [InlineData(SuicidePenalty.KILL, 0, -1)]
    public void ASuicideCostsWhatThePenaltySays(SuicidePenalty penalty, int killsBefore, int killsAfter)
    {
        MatchConfig config = Rules(teams: true);
        config.Rules.SuicidePenalty = penalty;
        Entity[] bodies = Seat(config, Team.BLUE, Team.RED);
        bodies[0].Set(new Kills(killsBefore));
        Tally(Team.BLUE).Set(new Kills(killsBefore));

        _world.Kill(bodies[0], isFall: true);
        _world.Judge();

        Assert.Equal(killsAfter, (bodies[0]).Find<Kills>()?.Value ?? 0);
        Assert.Equal(killsAfter, (Tally(Team.BLUE).Find<Kills>()?.Value ?? 0));
        Assert.Equal(1, (bodies[0]).Find<DeathCount>()?.Value ?? 0);
    }

    [Fact]
    public void ARewardedSuicidePaysTheNearestLivingEnemyAndNeverATeammate()
    {
        MatchConfig config = Rules(teams: true);
        config.Rules.SuicidePenalty = SuicidePenalty.REWARD_CLOSEST_ENEMY;
        Entity[] bodies = Seat(config, Team.BLUE, Team.BLUE, Team.RED, Team.RED);
        _world.Teleport(bodies[0], new Vec2(100, TestWorlds.FLOOR_Y));
        _world.Teleport(bodies[1], new Vec2(110, TestWorlds.FLOOR_Y));
        _world.Teleport(bodies[2], new Vec2(300, TestWorlds.FLOOR_Y));
        _world.Teleport(bodies[3], new Vec2(150, TestWorlds.FLOOR_Y));
        _world.Kill(bodies[3]);

        _world.Kill(bodies[0], PlayerOf(bodies[0]));
        _world.Judge();

        Assert.Equal([0, 0, 1, 0], KillsOf(bodies));
        Assert.Equal(1, (Tally(Team.RED).Find<Kills>()?.Value ?? 0));

        _world.NextFrame();
        _world.Kill(bodies[2]);
        _world.Kill(bodies[1], PlayerOf(bodies[1]));
        _world.Judge();
        Assert.Equal([0, 0, 1, 0], KillsOf(bodies));
    }

    [Fact]
    public void OnlyACreditedKillTakesFirstBlood()
    {
        Entity[] bodies = Seat(Rules(teams: true), Team.BLUE, Team.BLUE, Team.RED);

        _world.Kill(bodies[0], isFall: true);
        _world.Kill(bodies[1], PlayerOf(bodies[0]));
        _world.Judge();
        Assert.Empty(ListFirstBloods());

        _world.NextFrame();
        _world.Kill(bodies[2], PlayerOf(bodies[0]));
        _world.Judge();
        Assert.Single(ListFirstBloods());

        _world.NextFrame();
        Revive(bodies[2]);
        _world.Kill(bodies[2], PlayerOf(bodies[0]));
        _world.Judge();
        Assert.Empty(ListFirstBloods());
    }

    private List<Entity> ListFirstBloods()
    {
        List<Entity> calls = [];
        foreach ((Entity happening, GameEvent call) in _world.ListHappenings<GameEvent>())
        {
            if (call.Kind == GameEventKind.FIRST_BLOOD)
                calls.Add(happening);
        }

        return calls;
    }

    private Entity[] Seat(MatchConfig config, params Team?[] teams)
    {
        _world.Match(config, TestWorlds.Flat());
        Entity[] bodies = new Entity[teams.Length];
        for (int i = 0; i < teams.Length; i++)
        {
            bodies[i] = _world.Join(teams[i]);
        }

        return bodies;
    }

    private DeathKind Classify(Entity body, Entity? killer, bool isFall = false)
    {
        _world.NextFrame();
        Revive(body);
        _world.Kill(body, killer, isFall: isFall);
        _world.Judge();
        (Entity death, Death _) = _world.ListHappenings<Death>()[^1];
        return death.Get<DeathCause>().Kind;
    }

    private void Revive(Entity body)
    {
        body.Set(new SpawnRequested());
        _world.Run<SpawnSystem>();
    }

    private Entity Tally(Team team) => _world.Side(team);

    private static int[] KillsOf(Entity[] bodies)
    {
        int[] kills = new int[bodies.Length];
        for (int i = 0; i < bodies.Length; i++)
        {
            kills[i] = (bodies[i].Find<Kills>()?.Value ?? 0);
        }

        return kills;
    }

    private static Entity PlayerOf(Entity body) => body.FindTarget<Owner>()!.Value;

    private static MatchConfig Rules(bool teams = false) => new()
    {
        Rules = new ModeRules
        {
            Teams = teams,
            EndCondition = new NoEndConditionRules(),
            Objective = new NoObjectiveRules(),
            SpawnImmunity = 0,
        },
    };
}
