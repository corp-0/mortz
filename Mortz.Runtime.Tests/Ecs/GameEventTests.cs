using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Events;
using Mortz.Core.Match.Teams;
using Mortz.Core.Systems.Server.Announcements;
using Mortz.Core.Systems.Server.Match;
using Mortz.Runtime.Tests.Core;
using Xunit;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class GameEventTests : IDisposable
{
    private readonly TestWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public void TheFirstKillIsFirstBloodAndAParriedShellHumiliatesItsShooter()
    {
        Entity[] bodies = Seat(2);

        Kill(bodies[1], bodies[0], isOwnGoal: true);

        Assert.Equal([GameEventKind.FIRST_BLOOD, GameEventKind.HUMILIATION, GameEventKind.REGULAR_KILL], Kinds().Order());
        Assert.All(Events(), happening => Assert.Equal(bodies[0].FindTarget<Owner>()!.Value, happening.Entity.FindTarget<Actor>()));
    }

    [Fact]
    public void AnUncreditedDeathAnnouncesNothingButEndsTheVictimsStreak()
    {
        Entity[] bodies = Seat(2);
        bodies[0].Set(new Streak(4));

        Kill(bodies[0], null);

        Assert.Empty(Kinds());
        Assert.Equal(0, bodies[0].Get<Streak>().Count);
    }

    [Fact]
    public void AStreakAnnouncesAtFiveThenAtEveryOddCount()
    {
        Entity[] bodies = Seat(2);
        List<int> announced = [];
        for (int kill = 1; kill <= 7; kill++)
        {
            Kill(bodies[1], bodies[0], frames: MultiKillSystem.WINDOW_TICKS + 1);
            announced.AddRange(Magnitudes(GameEventKind.KILL_STREAK));
        }

        Assert.Equal([5, 7], announced);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(4, false)]
    public void KillingABigStreakIsAShutdown(int streak, bool isShutdown)
    {
        Entity[] bodies = Seat(2);
        bodies[1].Set(new Streak(streak));

        Kill(bodies[1], bodies[0]);

        Assert.Equal(isShutdown, Kinds().Contains(GameEventKind.SHUTDOWN));
    }

    [Fact]
    public void KillsInsideTheWindowChainAndOneFrameAnnouncesOnlyItsPeak()
    {
        Entity[] bodies = Seat(4);
        _world.NextFrame();
        _world.Kill(bodies[1], bodies[0].FindTarget<Owner>()!.Value);
        _world.Kill(bodies[2], bodies[0].FindTarget<Owner>()!.Value);
        _world.Judge();
        Assert.Equal([2], Magnitudes(GameEventKind.MULTI_KILL));

        Kill(bodies[3], bodies[0], frames: MultiKillSystem.WINDOW_TICKS);
        Assert.Equal([3], Magnitudes(GameEventKind.MULTI_KILL));

        Kill(bodies[1], bodies[0], frames: MultiKillSystem.WINDOW_TICKS + 1);
        Assert.Empty(Magnitudes(GameEventKind.MULTI_KILL));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void ThreeKillsFromOneBlastAreHolyShit(int blasts, bool isHolyShit)
    {
        Entity[] bodies = Seat(4);
        _world.NextFrame();
        Entity first = _world.Blast();
        Entity second = blasts == 1 ? first : _world.Blast();
        _world.Kill(bodies[1], bodies[0].FindTarget<Owner>()!.Value, first);
        _world.Kill(bodies[2], bodies[0].FindTarget<Owner>()!.Value, first);
        _world.Kill(bodies[3], bodies[0].FindTarget<Owner>()!.Value, second);
        _world.Judge();

        Assert.Equal(isHolyShit, Kinds().Contains(GameEventKind.HOLY_SHIT));
    }

    [Fact]
    public void RevengeSettlesTheGrudgeOnce()
    {
        Entity[] bodies = Seat(2);
        Kill(bodies[0], bodies[1]);

        Kill(bodies[1], bodies[0]);
        Assert.Contains(GameEventKind.REVENGE, Kinds());

        Kill(bodies[1], bodies[0]);
        Assert.DoesNotContain(GameEventKind.REVENGE, Kinds());
    }

    [Fact]
    public void KillingTheWholeEnemyTeamInsideTheWindowIsATeamWipe()
    {
        Entity[] bodies = Seat(3, Team.BLUE, Team.RED, Team.RED);
        Kill(bodies[1], bodies[0]);
        Kill(bodies[2], bodies[0], frames: TeamWipeSystem.WINDOW_TICKS);
        Assert.Contains(GameEventKind.TEAM_WIPE, Kinds());

        Kill(bodies[1], bodies[0]);
        Kill(bodies[2], bodies[0], frames: TeamWipeSystem.WINDOW_TICKS + 1);
        Assert.DoesNotContain(GameEventKind.TEAM_WIPE, Kinds());
    }

    [Fact]
    public void SuicidesChainWithTheirCauseUntilACreditedKill()
    {
        Entity[] bodies = Seat(2);
        Kill(bodies[0], bodies[0]);
        Kill(bodies[0], null, isFall: true, frames: SuicideRunSystem.WINDOW_TICKS);

        (Entity _, GameEvent suicide) = Assert.Single(Events(), happening => happening.Happening.Kind == GameEventKind.SUICIDE);
        Assert.Equal(2, suicide.Magnitude);
        Assert.Equal((byte)SuicideCause.FALL, suicide.Detail);

        Kill(bodies[1], bodies[0]);
        Kill(bodies[0], bodies[0]);
        Assert.Equal([1], Magnitudes(GameEventKind.SUICIDE));
    }

    private Entity[] Seat(int count, params Team?[] teams)
    {
        MatchConfig config = new()
        {
            Rules = new ModeRules
            {
                Teams = teams.Length > 0,
                EndCondition = new NoEndConditionRules(),
                SpawnImmunity = 0,
            },
        };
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

    private void Kill(Entity victim, Entity? killerBody, bool isOwnGoal = false, bool isFall = false, int frames = 1)
    {
        for (int i = 0; i < frames; i++)
        {
            _world.NextFrame();
        }

        if (victim.Has<Dead>())
        {
            victim.Set(new SpawnRequested());
            _world.Run<SpawnSystem>();
        }

        Entity? killer = null;
        if (killerBody is { } body)
            killer = body.FindTarget<Owner>()!.Value;
        _world.Kill(victim, killer, isFall: isFall, isOwnGoal: isOwnGoal);
        _world.Judge();
    }

    private IReadOnlyList<(Entity Entity, GameEvent Happening)> Events() => _world.ListHappenings<GameEvent>();

    private GameEventKind[] Kinds() => [.. Events().Select(happening => happening.Happening.Kind)];

    private int[] Magnitudes(GameEventKind kind) =>
        [.. Events().Where(happening => happening.Happening.Kind == kind).Select(happening => (int)happening.Happening.Magnitude)];
}
