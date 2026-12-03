using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Sim.Modifiers;
using Mortz.Core.Systems;
using Mortz.Core.Systems.Helpers;
using Mortz.Core.Terrain;
using Mortz.Runtime.Tests.Core;
using Xunit;
using static Mortz.Core.Sim.Modifiers.StatChange;
using Death = Mortz.Core.Components.Death;
using Explosion = Mortz.Core.Components.Explosion;

namespace Mortz.Runtime.Tests.Ecs;

internal static class SpawnAndStatsHelpers
{
    public static int GetImmunityTicks(TestWorld world, Entity body)
    {
        if (!body.TryGet(out SpawnImmunity immunity))
            return 0;
        return Math.Max(0, immunity.Until - world.Tick);
    }

    public static int GetRespawnTicks(TestWorld world, Entity body)
    {
        if (!body.TryGet(out RespawnTimer timer))
            return 0;
        return timer.Until - world.Tick;
    }
}

public class SpawnImmunityTests
{
    private const byte AIM_DOWN = 64;

    [Fact]
    public void SpawnProtection_BlocksFireForTheWholeWindow_AndComesBackOnRespawn()
    {
        using TestWorld world = new();
        world.Match(new MatchConfig(), TestWorlds.Flat(), [new SpawnPoint(new Vec2(100, TestWorlds.FLOOR_Y))]);
        Entity body = world.Join();

        Assert.Equal(SimConfig.SPAWN_IMMUNITY_TICKS, SpawnAndStatsHelpers.GetImmunityTicks(world, body));

        world.Input(body, 0, new PlayerInput(InputButtons.FIRE, AIM_DOWN));
        world.Step();
        Assert.Empty(world.ListHappenings<Explosion>());
        Assert.Empty(world.World.Query<ShellSeq>());
        Assert.Equal(SimConfig.MORTAR_MAX_AMMO, body.Get<Ammo>().Count);

        for (int seq = 1; seq < SimConfig.SPAWN_IMMUNITY_TICKS - 1; seq++)
        {
            world.Input(body, seq, new PlayerInput(InputButtons.NONE, AIM_DOWN));
            world.Step();
        }
        Assert.Equal(1, SpawnAndStatsHelpers.GetImmunityTicks(world, body));

        int finalProtectedSeq = SimConfig.SPAWN_IMMUNITY_TICKS - 1;
        world.Input(body, finalProtectedSeq, new PlayerInput(InputButtons.NONE, AIM_DOWN));
        world.Step();
        Assert.Equal(0, SpawnAndStatsHelpers.GetImmunityTicks(world, body));
        Assert.Empty(world.ListHappenings<Explosion>());

        int firstLegalSeq = SimConfig.SPAWN_IMMUNITY_TICKS;
        world.Input(body, firstLegalSeq, new PlayerInput(InputButtons.FIRE, AIM_DOWN));
        world.Step();
        Assert.Single(world.ListHappenings<Explosion>());
        Assert.Equal(0, body.Get<Health>().Value);
        Assert.True(SpawnAndStatsHelpers.GetRespawnTicks(world, body) > 0);

        int seqAfterDeath = firstLegalSeq + 1;
        while (body.Has<Dead>())
        {
            world.Input(body, seqAfterDeath++, new PlayerInput(InputButtons.NONE));
            world.Step();
        }

        Assert.Equal(SimConfig.MAX_HEALTH, body.Get<Health>().Value);
        Assert.Equal(SimConfig.SPAWN_IMMUNITY_TICKS, SpawnAndStatsHelpers.GetImmunityTicks(world, body));
        Assert.Equal(seqAfterDeath - 1 + SimConfig.SPAWN_IMMUNITY_TICKS,
            body.Get<FireFence>().Seq);
    }

    [Fact]
    public void LateProtectedPress_MustNotFire_OnceTheTimerHasRunOut()
    {
        MatchConfig config = new()
        {
            Rules = new ModeRules { SpawnImmunity = 2f / SimConfig.TICK_RATE },
        };
        using TestWorld world = new();
        world.Match(config, TestWorlds.Flat(), [new SpawnPoint(new Vec2(100, TestWorlds.FLOOR_Y))]);
        Entity body = world.Join();

        world.Step();
        world.Input(body, 0, new PlayerInput(InputButtons.FIRE, AIM_DOWN));
        world.Step();

        Assert.Equal(0, SpawnAndStatsHelpers.GetImmunityTicks(world, body));
        Assert.Empty(world.World.Query<ShellSeq>());
        Assert.Empty(world.ListHappenings<Explosion>());
        Assert.Equal(SimConfig.MORTAR_MAX_AMMO, body.Get<Ammo>().Count);

        world.Input(body, 1, new PlayerInput(InputButtons.NONE, AIM_DOWN));
        world.Step();
        world.Input(body, 2, new PlayerInput(InputButtons.FIRE, AIM_DOWN));
        world.Step();
        Assert.Single(world.ListHappenings<Explosion>());
    }

    [Fact]
    public void ProtectedLateJoiner_TakesNoBlastDamage()
    {
        SpawnPoint[] closeSpawns =
        [
            new(new Vec2(100, TestWorlds.FLOOR_Y)),
            new(new Vec2(120, TestWorlds.FLOOR_Y)),
        ];
        using TestWorld protectedWorld = new();
        protectedWorld.Match(new MatchConfig(), TestWorlds.Flat(), closeSpawns);
        Entity shooter = protectedWorld.Join();

        for (int seq = 0; seq < SimConfig.SPAWN_IMMUNITY_TICKS; seq++)
        {
            protectedWorld.Input(shooter, seq, new PlayerInput(InputButtons.NONE));
            protectedWorld.Step();
        }
        Entity victim = protectedWorld.Join();
        protectedWorld.Input(shooter, SimConfig.SPAWN_IMMUNITY_TICKS,
            new PlayerInput(InputButtons.FIRE, AIM_DOWN));
        protectedWorld.Input(victim, 0, new PlayerInput(InputButtons.NONE));
        protectedWorld.Step();

        Assert.Single(protectedWorld.ListHappenings<Explosion>());
        Assert.True(SpawnAndStatsHelpers.GetImmunityTicks(protectedWorld, victim) > 0);
        Assert.Equal(SimConfig.MAX_HEALTH, victim.Get<Health>().Value);

        MatchConfig vulnerableConfig = new()
        {
            Rules = new ModeRules { SpawnImmunity = 0 },
        };
        using TestWorld vulnerableWorld = new();
        vulnerableWorld.Match(vulnerableConfig, TestWorlds.Flat(), closeSpawns);
        Entity vulnerableShooter = vulnerableWorld.Join();
        Entity vulnerableVictim = vulnerableWorld.Join();
        vulnerableWorld.Input(vulnerableShooter, 0, new PlayerInput(InputButtons.FIRE, AIM_DOWN));
        vulnerableWorld.Input(vulnerableVictim, 0, new PlayerInput(InputButtons.NONE));
        vulnerableWorld.Step();

        Assert.True(vulnerableVictim.Get<Health>().Value < SimConfig.MAX_HEALTH);
    }
}

public class PerPlayerStatsTests
{
    private const int FIRE_TICK = 5;

    [Fact]
    public void FasterModifier_MovesOnlyThatPlayerFarther()
    {
        using TestWorld world = new();
        world.Match(TestWorlds.ProductionConfig, TestWorlds.Flat(), [new SpawnPoint(new Vec2(100, TestWorlds.FLOOR_Y))]);
        Entity body1 = world.Join();
        Entity body2 = world.Join();
        world.AddModifier(body2, new StatsModifier(ModifierId.SPECIAL,
            Mul(Stat.MAX_RUN_SPEED, 2f), Mul(Stat.GROUND_ACCEL, 2f)));
        float start1 = body1.Get<Position>().Value.X;
        float start2 = body2.Get<Position>().Value.X;

        for (int t = 0; t < 15; t++)
        {
            world.Input(body1, t, new PlayerInput(InputButtons.RIGHT));
            world.Input(body2, t, new PlayerInput(InputButtons.RIGHT));
            world.Step();
        }

        float run1 = body1.Get<Position>().Value.X - start1;
        float run2 = body2.Get<Position>().Value.X - start2;
        Assert.True(run1 > 0);
        Assert.True(run2 > run1 * 1.3f,
            $"modified player ran {run2} px, unmodified {run1} px");
    }

    [Fact]
    public void ParryRadiusModifier_DeflectsFartherOut()
    {
        float near = DeflectDistance(null);
        float far = DeflectDistance(new StatsModifier(ModifierId.WATER,
            Mul(Stat.PARRY_RADIUS, 4f)));
        Assert.True(far > near + 30,
            $"quadrupled radius deflected at {far} px, base radius at {near} px");
    }

    [Fact]
    public void RemovingAModifier_RestoresExactlyThePreAddStats()
    {
        using TestWorld world = new();
        world.Match(TestWorlds.ProductionConfig, TestWorlds.Flat());
        Entity body = world.Join();
        RunStats runBefore = body.Get<RunStats>();
        ParryStats parryBefore = body.Get<ParryStats>();

        world.AddModifier(body, new StatsModifier(ModifierId.ICE,
            Mul(Stat.GROUND_FRICTION, 0.2f), Add(Stat.MAX_RUN_SPEED, 100f)));
        RunStats runModified = body.Get<RunStats>();
        Assert.NotEqual(runBefore.GroundFriction, runModified.GroundFriction);
        Assert.NotEqual(runBefore.MaxSpeed, runModified.MaxSpeed);

        world.RemoveModifier(body, ModifierId.ICE);
        Assert.Equal(runBefore, body.Get<RunStats>());
        Assert.Equal(parryBefore, body.Get<ParryStats>());
    }

    private static float DeflectDistance(StatsModifier? parrierModifier)
    {
        using TestWorld world = new();
        world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat(),
        [
            new SpawnPoint(new Vec2(241, TestWorlds.FLOOR_Y)),
            new SpawnPoint(new Vec2(130, TestWorlds.FLOOR_Y)),
        ]);
        Entity parrier = world.Join();
        Entity shooter = world.Join();
        if (parrierModifier != null)
            world.AddModifier(parrier, parrierModifier);

        for (int t = 0; t < 120; t++)
        {
            world.Input(parrier, t, new PlayerInput(t >= FIRE_TICK ? InputButtons.PARRY : InputButtons.NONE));
            world.Input(shooter, t, new PlayerInput(t == FIRE_TICK ? InputButtons.FIRE : InputButtons.NONE));
            world.Step();
            IReadOnlyList<(Entity Entity, ShellSeq Shell, Position Position)> shells =
                world.World.Query<ShellSeq, Position>();
            if (shells.Count == 1 && shells[0].Entity.Has<Deflected>())
                return parrier.Get<Position>().Value.X - shells[0].Position.Value.X;
        }
        Assert.Fail("the shell never deflected");
        return 0;
    }
}

public class MapZoneSimTests
{
    private static MapZones LowGravity(ZoneShape shape) => new(
        [new MapZone("space", ["space"], shape,
            new StatsModifier(ModifierId.ZONE, Mul(Stat.GRAVITY, 0.1f)))]);

    [Fact]
    public void LowGravityZone_SlowsTheFallInsideIt()
    {
        MapZones zones = LowGravity(ZoneShape.Rect(0, 0,
            TestWorlds.WIDTH, (int)TestWorlds.FLOOR_Y));
        using TestWorld zoned = new();
        zoned.Match(TestWorlds.ProductionConfig, TestWorlds.Flat(), zones: zones);
        using TestWorld plain = new();
        plain.Match(TestWorlds.ProductionConfig, TestWorlds.Flat());
        Entity zonedBody = zoned.Join();
        Entity plainBody = plain.Join();

        for (int t = 0; t < 20; t++)
        {
            PlayerInput input = new(t == 0 ? InputButtons.JUMP : InputButtons.NONE);
            zoned.Input(zonedBody, t, input);
            plain.Input(plainBody, t, input);
            zoned.Step();
            plain.Step();
        }

        float zonedRise = TestWorlds.FLOOR_Y - zonedBody.Get<Position>().Value.Y;
        float plainRise = TestWorlds.FLOOR_Y - plainBody.Get<Position>().Value.Y;
        Assert.True(zonedRise > plainRise + 10,
            $"zoned player rose {zonedRise} px, unzoned {plainRise} px");
    }

    [Fact]
    public void LeavingTheZone_RestoresBaseStats()
    {
        MapZones zones = LowGravity(ZoneShape.Circle(100, 100, 40));
        using TestWorld world = new();
        world.Match(TestWorlds.ProductionConfig, TestWorlds.Flat(), zones: zones);
        Entity body = world.Join();

        float inside = FreefallTickSpeed(world, body, at: new Vec2(100, 116), tick: 0);
        float outside = FreefallTickSpeed(world, body, at: new Vec2(300, 116), tick: 1);

        Assert.True(inside < outside * 0.2f,
            $"gained {inside} px/s inside the zone, {outside} px/s outside");
    }

    [Fact]
    public void PredictionMatchesServer_AcrossZoneBoundaries()
    {
        MapZones zones = new(
        [
            new MapZone("space", [], ZoneShape.Rect(0, 0, 200, (int)TestWorlds.FLOOR_Y),
                new StatsModifier(ModifierId.ZONE,
                    Mul(Stat.GRAVITY, 0.2f), Add(Stat.TOTAL_JUMPS, 2))),
            new MapZone("mud", [], ZoneShape.Circle(250, (int)TestWorlds.FLOOR_Y, 60),
                new StatsModifier(ModifierId.ZONE,
                    Mul(Stat.MAX_RUN_SPEED, 0.5f))),
        ]);
        using TestWorld server = new();
        server.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat(), zones: zones);
        Entity serverBody = server.Join();
        using TestWorld predicted = new();
        predicted.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat(), zones: zones);
        Entity predictedBody = predicted.Join();

        for (int t = 0; t < 300; t++)
        {
            InputButtons buttons = (t / 40) % 2 == 0
                ? InputButtons.RIGHT
                : InputButtons.LEFT;
            if (t % 8 == 0)
                buttons |= InputButtons.JUMP;
            PlayerInput input = new(buttons);
            server.Input(serverBody, t, input);
            server.Step();
            StepPredicted(predicted, predictedBody, t, input);

            Assert.Equal(serverBody.Get<Position>(), predictedBody.Get<Position>());
            Assert.Equal(serverBody.Get<Velocity>(), predictedBody.Get<Velocity>());
            Assert.Equal(serverBody.Has<Grounded>(), predictedBody.Has<Grounded>());
            Assert.Equal(serverBody.Get<RunStats>(), predictedBody.Get<RunStats>());
            Assert.Equal(serverBody.Get<FallStats>(), predictedBody.Get<FallStats>());
            Assert.Equal(serverBody.Get<JumpStats>(), predictedBody.Get<JumpStats>());
            Assert.Equal(serverBody.Get<DashStats>(), predictedBody.Get<DashStats>());
            Assert.Equal(serverBody.Get<RopeStats>(), predictedBody.Get<RopeStats>());
            Assert.Equal(serverBody.Get<ParryStats>(), predictedBody.Get<ParryStats>());
            Assert.Equal(serverBody.Get<WeaponStats>(), predictedBody.Get<WeaponStats>());
            Assert.Equal(serverBody.Get<VitalStats>(), predictedBody.Get<VitalStats>());
        }
    }

    [Fact]
    public void NegativeGravityAcceleratesPlayersAndMortarsUpward()
    {
        MapZones zones = new(
        [
            new MapZone("inverted", [], ZoneShape.Rect(0, 0, 200, 200),
                new StatsModifier(ModifierId.ZONE,
                    Mul(Stat.GRAVITY, -1), Mul(Stat.MORTAR_GRAVITY, -1))),
        ]);
        TerrainMask empty = new(400, 400, (_, _) => false, (_, _) => false);
        using TestWorld world = new();
        world.Match(TestWorlds.ProductionConfig, empty, zones: zones);
        Entity body = world.Join();
        world.Teleport(body, new Vec2(100, 116));
        world.Input(body, 0, new PlayerInput(InputButtons.NONE));
        world.Step();
        Entity shell = world.World.Spawn();
        shell.Set(new ShellSeq(0));
        shell.Set(new Position(new Vec2(150, 40)));
        shell.Relate<Shooter>(body.FindTarget<Owner>()!.Value);
        shell.Set(new Velocity(Vec2.Zero));
        shell.Set(new ShellFuse(world.Tick + SimConfig.MORTAR_MAX_LIFETIME_TICKS));
        world.Input(body, 1, new PlayerInput(InputButtons.NONE));
        world.Step();

        Assert.True(body.Get<Velocity>().Value.Y < 0);
        Assert.True(shell.Get<Velocity>().Value.Y < 0);
    }

    private static void StepPredicted(TestWorld world, Entity body, int seq, PlayerInput input)
    {
        world.Tick++;
        body.Set(new InputFrame(input, input, InputButtons.NONE, seq, [new ConsumedInput(seq, input)]));
        StageContext stage = StageContext.ForPrediction(world.World, world.Tick, body);
        foreach (ISystem system in Pipelines.BuildPrediction())
        {
            system.Run(stage);
        }
    }

    private static float FreefallTickSpeed(TestWorld world, Entity body, Vec2 at, int tick)
    {
        world.Teleport(body, at);
        world.Input(body, tick, new PlayerInput(InputButtons.NONE));
        world.Step();
        return body.Get<Velocity>().Value.Y;
    }
}

public class SpawnPointTests
{
    private static readonly SpawnPoint[] _authored = [new(new Vec2(100, 250)), new(new Vec2(300, 250))];

    [Fact]
    public void AuthoredPoints_AreHandedOutBySeat_AndCycleWhenTheyRunOut()
    {
        using TestWorld world = new();
        world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat(), _authored);

        Entity first = world.Join();
        Entity second = world.Join();
        Entity third = world.Join();

        Assert.Equal(new Vec2(100, 250), first.Get<Position>().Value);
        Assert.Equal(new Vec2(300, 250), second.Get<Position>().Value);
        Assert.Equal(new Vec2(100, 250), third.Get<Position>().Value);
    }

    [Fact]
    public void AuthoredPointDoesNotNeedTerrainSupport()
    {
        Vec2 spawn = new(300, 200);
        using TestWorld world = new();
        world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat(), [new SpawnPoint(spawn)]);

        Entity body = world.Join();

        Assert.Equal(spawn, body.Get<Position>().Value);
        Assert.False(body.Has<Grounded>());
    }

    [Fact]
    public void Respawn_ReusesTheAuthoredPoint_AndFallsIfTheFloorIsGone()
    {
        TerrainMask terrain = new(TestWorlds.WIDTH, TestWorlds.HEIGHT,
            solid: (x, _) => x < TestWorlds.WALL_LEFT || x >= TestWorlds.WALL_RIGHT,
            destructible: (_, y) => y >= TestWorlds.FLOOR_Y);
        Vec2 spawn = new(100, TestWorlds.FLOOR_Y);
        using TestWorld world = new();
        world.Match(TestWorlds.NoSpawnProtectionConfig, terrain, [new SpawnPoint(spawn)]);
        Entity body = world.Join();

        int sequence = 0;
        Step(world, body, ref sequence, InputButtons.FIRE, 64);
        Assert.True(SpawnAndStatsHelpers.GetRespawnTicks(world, body) > 0);
        Assert.False(BodyShape.IsOnGround(world.Terrain, spawn));

        while (body.Has<Dead>())
        {
            Step(world, body, ref sequence, InputButtons.NONE, 64);
        }

        Assert.Equal(spawn, body.Get<Position>().Value);
        Assert.False(body.Has<Grounded>());
        Step(world, body, ref sequence, InputButtons.NONE, 64);
        Assert.True(body.Get<Position>().Value.Y > spawn.Y);
    }

    [Fact]
    public void MapWithoutPoints_FallsBackToTheColumnSearch()
    {
        using TestWorld world = new();
        world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat());

        Entity first = world.Join();
        Entity second = world.Join();

        Vec2 firstPosition = first.Get<Position>().Value;
        Vec2 secondPosition = second.Get<Position>().Value;
        Assert.Equal(TestWorlds.FLOOR_Y, firstPosition.Y);
        Assert.Equal(TestWorlds.FLOOR_Y, secondPosition.Y);
        Assert.True(first.Has<Grounded>());
        Assert.True(second.Has<Grounded>());
        Assert.NotEqual(firstPosition.X, secondPosition.X);
        Assert.InRange(firstPosition.X, TestWorlds.WALL_LEFT, TestWorlds.WALL_RIGHT);
        Assert.InRange(secondPosition.X, TestWorlds.WALL_LEFT, TestWorlds.WALL_RIGHT);
    }

    private static void Step(TestWorld world, Entity body, ref int sequence, InputButtons buttons, byte aim)
    {
        world.Input(body, sequence++, new PlayerInput(buttons, aim));
        world.Step();
    }
}

public class EscalatingRespawnTests
{
    [Fact]
    public void SimulationCountsEachDeathOnceAndRespawnsOnTheCappedSchedule()
    {
        using TestWorld world = new();
        world.Match(new MatchConfig
        {
            Rules = new ModeRules
            {
                SpawnImmunity = 0,
                Respawn = new EscalatingRespawnRules { BaseDelay = 0, Increase = 0.25f, MaximumDelay = 0.5f },
            },
        }, TestWorlds.Flat());
        Entity body = world.Join();
        foreach (int delay in new[] { 1, 15, 30, 30 })
        {
            world.Kill(body);
            world.Kill(body);
            world.Judge();
            Assert.Single(world.ListHappenings<Death>());
            Assert.Equal(delay, SpawnAndStatsHelpers.GetRespawnTicks(world, body));
            world.Step();
            for (int remaining = delay - 1; remaining > 0; remaining--)
            {
                Assert.False(!body.Has<Dead>());
                Assert.Equal(remaining, SpawnAndStatsHelpers.GetRespawnTicks(world, body));
                world.Kill(body);
                world.Step();
            }
            Assert.True(!body.Has<Dead>());
        }
    }
}
