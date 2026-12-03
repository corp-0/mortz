using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Teams;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Helpers;
using Mortz.Core.Terrain;
using Mortz.Runtime.Tests.Core;
using Xunit;
using Death = Mortz.Core.Components.Death;

namespace Mortz.Runtime.Tests.Ecs;

public class SimulationTests
{
    private static TestWorld CreateFlatWorld()
    {
        TestWorld world = new();
        world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat());
        return world;
    }

    [Fact]
    public void DeadBodyStaysDeadWhenRespawnIsOff()
    {
        MatchConfig config = new()
        {
            Rules = new ModeRules { SpawnImmunity = 0, Respawn = new NoRespawnRules() },
        };
        using TestWorld world = new();
        world.Match(config, TestWorlds.Flat());
        Entity body = world.Join();
        world.Kill(body);
        world.Step();
        Vec2 corpse = body.Get<Position>().Value;
        Assert.False(body.Has<RespawnTimer>());
        for (int i = 0; i < SimConfig.RESPAWN_DELAY_TICKS * 2; i++)
        {
            world.Input(body, i, new PlayerInput(InputButtons.RIGHT | InputButtons.JUMP |
                InputButtons.FIRE | InputButtons.PARRY | InputButtons.ROPE));
            world.Step();
        }

        Assert.False(!body.Has<Dead>());
        Assert.Equal(corpse, body.Get<Position>().Value);
        Assert.Empty(world.World.Query<ShellSeq>());
    }

    [Theory]
    [InlineData("explosion")]
    [InlineData("fall")]
    public void EveryDeathPathEmitsOneDeath(string cause)
    {
        using TestWorld world = CreateFlatWorld();
        Entity body = world.Join();
        if (cause == "fall")
        {
            world.Teleport(body, new Vec2(200, world.Terrain.Height + SimConfig.DEATH_PIT_DEPTH + 100));
        }

        if (cause == "explosion")
        {
            world.Input(body, 0, new PlayerInput(InputButtons.FIRE, 64));
        }

        world.Step();
        Assert.Single(world.ListHappenings<Death>());
        Assert.Equal(1, body.Get<DeathCount>().Value);
        world.Step();
        Assert.Empty(world.ListHappenings<Death>());
        Assert.Equal(1, body.Get<DeathCount>().Value);
    }

    [Fact]
    public void TeamPlayersUseOnlyTheirOwnedSpawnPool()
    {
        MatchConfig config = new()
        {
            Rules = new ModeRules { Teams = true, SpawnImmunity = 0 },
        };
        SpawnPoint[] spawns =
        [
            new(new Vec2(100, 100), Team.BLUE),
            new(new Vec2(200, 100), Team.RED),
            new(new Vec2(300, 100), Team.BLUE),
            new(new Vec2(400, 100), Team.RED),
        ];
        using TestWorld world = new();
        world.Match(config, TestWorlds.Flat(), spawns);

        Entity first = world.Join(Team.BLUE);
        Entity second = world.Join(Team.RED);
        Entity third = world.Join(Team.BLUE);
        Entity fourth = world.Join(Team.RED);

        Assert.Equal(new Vec2(100, 100), first.Get<Position>().Value);
        Assert.Equal(new Vec2(200, 100), second.Get<Position>().Value);
        Assert.Equal(new Vec2(300, 100), third.Get<Position>().Value);
        Assert.Equal(new Vec2(400, 100), fourth.Get<Position>().Value);
    }

    [Fact]
    public void TeamWithoutOwnedSpawnsUsesNeutralPool()
    {
        MatchConfig config = new()
        {
            Rules = new ModeRules { Teams = true, SpawnImmunity = 0 },
        };
        SpawnPoint neutral = new(new Vec2(100, 100));
        using TestWorld world = new();
        world.Match(config, TestWorlds.Flat(), [neutral, new SpawnPoint(new Vec2(200, 100), Team.BLUE)]);

        Entity body = world.Join(Team.RED);

        Assert.Equal(neutral.Position, body.Get<Position>().Value);
    }

    [Fact]
    public void TeamOwnershipIsIgnoredWhenTeamsAreOff()
    {
        SpawnPoint[] spawns =
        [
            new(new Vec2(100, 100), Team.BLUE),
            new(new Vec2(200, 100), Team.RED),
        ];
        using TestWorld world = new();
        world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat(), spawns);

        Entity first = world.Join();
        Entity second = world.Join();

        Assert.Equal(spawns[0].Position, first.Get<Position>().Value);
        Assert.Equal(spawns[1].Position, second.Get<Position>().Value);
    }

    [Fact]
    public void SameInputs_ProduceIdenticalState_Determinism()
    {
        using TestWorld a = CreateFlatWorld();
        using TestWorld b = CreateFlatWorld();
        TestWorld[] worlds = [a, b];
        Entity[] firstBodies = [a.Join(), b.Join()];
        Entity[] secondBodies = [a.Join(), b.Join()];

        for (int t = 0; t < 600; t++)
        {
            PlayerInput first = new((InputButtons)((t / 7) % 128), (byte)(t * 5));
            PlayerInput second = new((InputButtons)((t / 11) % 128), (byte)(t * 13));
            for (int i = 0; i < worlds.Length; i++)
            {
                worlds[i].Input(firstBodies[i], t, first);
                worlds[i].Input(secondBodies[i], t, second);
                worlds[i].Step();
            }
        }

        Assert.Equal(a.Tick, b.Tick);
        AssertSameBody(firstBodies[0], firstBodies[1]);
        AssertSameBody(secondBodies[0], secondBodies[1]);
    }

    private static void AssertSameBody(Entity expected, Entity actual)
    {
        Assert.Equal(expected.Get<Position>(), actual.Get<Position>());
        Assert.Equal(expected.Get<Velocity>(), actual.Get<Velocity>());
        Assert.Equal(expected.Has<Grounded>(), actual.Has<Grounded>());
        Assert.Equal(expected.Find<JumpsLeft>(), actual.Find<JumpsLeft>());
        Assert.Equal(expected.Find<Coyote>(), actual.Find<Coyote>());
        Assert.Equal(expected.Find<DashCooldown>(), actual.Find<DashCooldown>());
        Assert.Equal(expected.Find<RopeCooldown>(), actual.Find<RopeCooldown>());
        Assert.Equal(expected.Find<Ammo>(), actual.Find<Ammo>());
        Assert.Equal(expected.Find<ReloadTimer>(), actual.Find<ReloadTimer>());
        Assert.Equal(expected.Find<ParryWindow>(), actual.Find<ParryWindow>());
        Assert.Equal(expected.Find<ParryCooldown>(), actual.Find<ParryCooldown>());
        Assert.Equal(expected.Find<Aim>(), actual.Find<Aim>());
        Assert.Equal(expected.Find<Health>(), actual.Find<Health>());
        Assert.Equal(expected.Has<Dead>(), actual.Has<Dead>());
        Assert.Equal(expected.Find<InputAck>(), actual.Find<InputAck>());
        Assert.Equal(expected.Find<HeldButtons>(), actual.Find<HeldButtons>());
        AssertSameHook(FindHook(expected), FindHook(actual));
        Assert.Equal(expected.Find<DeathCount>(), actual.Find<DeathCount>());
    }

    private static Entity? FindHook(Entity body) => body.FindTargetedBy<Thrower>();

    private static void AssertSameHook(Entity? expected, Entity? actual)
    {
        Assert.Equal(expected is not null, actual is not null);
        if (expected is not { } left || actual is not { } right)
            return;

        Assert.Equal(left.Find<Position>(), right.Find<Position>());
        Assert.Equal(left.Find<Velocity>(), right.Find<Velocity>());
        Assert.Equal(left.Find<RopeLength>(), right.Find<RopeLength>());
    }

    [Fact]
    public void PlayersSpawnStandingOnTerrain()
    {
        using TestWorld world = CreateFlatWorld();
        Entity[] bodies = [world.Join(), world.Join(), world.Join()];

        foreach (Entity body in bodies)
        {
            Vec2 position = body.Get<Position>().Value;
            Assert.False(BodyShape.IsBlocked(world.Terrain, position));
            Assert.True(BodyShape.IsOnGround(world.Terrain, position));
        }
    }

    [Fact]
    public void FallingOutTheBottom_Respawns()
    {
        TerrainMask terrain = new(400, 300,
            solid: (x, y) => y >= 250 && x < 300,
            destructible: (_, _) => false);
        using TestWorld world = new();
        world.Match(TestWorlds.NoSpawnProtectionConfig, terrain);
        Entity body = world.Join();
        Vec2 spawn = body.Get<Position>().Value;
        Assert.True(BodyShape.IsOnGround(terrain, spawn));

        bool fell = false;
        for (int t = 0; t < 10 * SimConfig.TICK_RATE; t++)
        {
            world.Input(body, t, new PlayerInput(InputButtons.RIGHT));
            world.Step();
            fell |= body.Get<Position>().Value.Y > 300;
            if (fell)
                break;
        }

        Assert.True(fell);

        for (int i = 0; i < SimConfig.TICK_RATE && !body.Has<RespawnTimer>(); i++)
        {
            world.Step();
        }

        Assert.True(body.Has<RespawnTimer>());

        for (int i = 0; i < SimConfig.RESPAWN_DELAY_TICKS + SimConfig.TICK_RATE && !body.Has<Grounded>(); i++)
        {
            world.Step();
        }

        Assert.Equal(spawn, body.Get<Position>().Value);
        Assert.True(body.Has<Grounded>());
    }

    [Fact]
    public void TeleportMovesThePlayerAndDropsTransients()
    {
        using TestWorld world = CreateFlatWorld();
        Entity body = world.Join();
        world.Join();
        world.Input(body, 0, new PlayerInput(InputButtons.ROPE | InputButtons.DASH, 0));
        world.Step();
        Vec2 target = new(200, TestWorlds.FLOOR_Y);

        world.Teleport(body, target);

        Assert.Equal(target, body.Get<Position>().Value);
        Assert.Equal(Vec2.Zero, body.Get<Velocity>().Value);
        Assert.Empty(body.TargetedBy<Thrower>());
        Assert.False(body.Has<DashCooldown>());
        Assert.True(body.Has<Grounded>());
    }

    [Fact]
    public void TeleportIsTheSpotTheNextStepSimulatesFrom()
    {
        using TestWorld world = CreateFlatWorld();
        Entity body = world.Join();
        world.Join();
        Vec2 target = new(120, 100);

        world.Teleport(body, target);
        world.Step();

        Assert.Equal(target.X, body.Get<Position>().Value.X);
        Assert.True(body.Get<Position>().Value.Y > target.Y);
    }
}
