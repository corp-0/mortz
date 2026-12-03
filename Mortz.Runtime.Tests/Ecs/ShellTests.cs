using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Terrain;
using Mortz.Runtime.Tests.Core;
using Xunit;
using Death = Mortz.Core.Components.Death;
using Explosion = Mortz.Core.Components.Explosion;

namespace Mortz.Runtime.Tests.Ecs;

public class ShellTests
{
    private const byte AIM_RIGHT = 0;
    private const byte AIM_DOWN = 64;
    private const byte AIM_UP = 192;
    private const byte AIM_UP_LEFT = 160;

    private static void StepWith(TestWorld world, Entity body, ref int seq, InputButtons buttons, byte aim)
    {
        world.Input(body, seq++, new PlayerInput(buttons, aim));
        world.Step();
    }

    private static IReadOnlyList<(Entity Entity, ShellSeq A, Position B, Velocity C)> ListShells(TestWorld world) =>
        world.World.Query<ShellSeq, Position, Velocity>();

    private static int ReloadTicksLeft(TestWorld world, Entity body)
    {
        if (!body.TryGet(out ReloadTimer timer))
            return 0;
        return timer.Until - world.Tick;
    }

    private static TerrainMask DestructibleFloor() => new(
        TestWorlds.WIDTH, TestWorlds.HEIGHT,
        solid: (x, _) => x < TestWorlds.WALL_LEFT || x >= TestWorlds.WALL_RIGHT,
        destructible: (_, y) => y >= TestWorlds.FLOOR_Y);

    private static (TestWorld World, Entity Body) StartMatch(TerrainMask terrain, MatchConfig config)
    {
        TestWorld world = new();
        world.Match(config, terrain);
        Entity body = world.Join();
        return (world, body);
    }

    [Fact]
    public void FirePress_SpawnsOneShell_HoldingDoesNotRepeat()
    {
        (TestWorld world, Entity body) = StartMatch(TestWorlds.Flat(), TestWorlds.NoSpawnProtectionConfig);
        using TestWorld _ = world;
        int seq = 0;

        for (int t = 0; t < 30; t++)
        {
            StepWith(world, body, ref seq, InputButtons.FIRE, AIM_UP);
        }

        (Entity shell, ShellSeq _, Position _, Velocity velocity) = Assert.Single(ListShells(world));
        Assert.Equal(body.FindTarget<Owner>()!.Value, shell.FindTarget<Shooter>());
        Assert.True(velocity.Value.Y < 0, "fired up, shell must move up");
        Assert.Equal(SimConfig.MORTAR_MAX_AMMO - 1, body.Get<Ammo>().Count);
    }

    [Fact]
    public void NoCooldown_BackToBackPressesAllFire()
    {
        (TestWorld world, Entity body) = StartMatch(TestWorlds.Flat(), TestWorlds.NoSpawnProtectionConfig);
        using TestWorld _ = world;
        int seq = 0;

        for (int shot = 0; shot < 3; shot++)
        {
            StepWith(world, body, ref seq, InputButtons.FIRE, AIM_UP);
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_UP);
        }

        Assert.Equal(3, ListShells(world).Count);
        Assert.Equal(SimConfig.MORTAR_MAX_AMMO - 3, body.Get<Ammo>().Count);
    }

    [Fact]
    public void EmptyMagazine_AutoReloadsOneShellPerSecond()
    {
        (TestWorld world, Entity body) = StartMatch(TestWorlds.Flat(), TestWorlds.NoSpawnProtectionConfig);
        using TestWorld _ = world;
        int seq = 0;

        for (int shot = 0; shot < SimConfig.MORTAR_MAX_AMMO; shot++)
        {
            StepWith(world, body, ref seq, InputButtons.FIRE, AIM_UP_LEFT);
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_UP_LEFT);
        }

        Assert.Equal(0, body.Get<Ammo>().Count);
        Assert.True(ReloadTicksLeft(world, body) > 0, "empty magazine must reload by itself");

        int shellsBefore = ListShells(world).Count;
        int reloadBefore = ReloadTicksLeft(world, body);
        StepWith(world, body, ref seq, InputButtons.FIRE, AIM_UP_LEFT);
        Assert.Equal(shellsBefore, ListShells(world).Count);
        Assert.Equal(reloadBefore - 1, ReloadTicksLeft(world, body));

        for (int t = 0; t < SimConfig.MORTAR_RELOAD_TICKS; t++)
        {
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_UP_LEFT);
        }

        Assert.Equal(1, body.Get<Ammo>().Count);

        for (int t = 0; t < 4 * SimConfig.MORTAR_RELOAD_TICKS; t++)
        {
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_UP_LEFT);
        }

        Assert.Equal(SimConfig.MORTAR_MAX_AMMO, body.Get<Ammo>().Count);
        Assert.Equal(0, ReloadTicksLeft(world, body));
    }

    [Fact]
    public void ManualReload_TopsUpOneShellQuickly()
    {
        (TestWorld world, Entity body) = StartMatch(TestWorlds.Flat(), TestWorlds.NoSpawnProtectionConfig);
        using TestWorld _ = world;
        int seq = 0;

        StepWith(world, body, ref seq, InputButtons.FIRE, AIM_UP);
        StepWith(world, body, ref seq, InputButtons.RELOAD, AIM_UP);
        Assert.True(ReloadTicksLeft(world, body) > 0);

        for (int t = 0; t < SimConfig.MORTAR_RELOAD_TICKS; t++)
        {
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_UP);
        }

        Assert.Equal(SimConfig.MORTAR_MAX_AMMO, body.Get<Ammo>().Count);
        Assert.Equal(0, ReloadTicksLeft(world, body));
    }

    [Fact]
    public void ReloadAtFullMagazine_DoesNothing()
    {
        (TestWorld world, Entity body) = StartMatch(TestWorlds.Flat(), TestWorlds.NoSpawnProtectionConfig);
        using TestWorld _ = world;
        int seq = 0;

        StepWith(world, body, ref seq, InputButtons.RELOAD, AIM_UP);
        Assert.Equal(0, ReloadTicksLeft(world, body));
        Assert.Equal(SimConfig.MORTAR_MAX_AMMO, body.Get<Ammo>().Count);
    }

    [Fact]
    public void FiringMidReload_KeepsBankedShells_ScrapsTheOneInProgress()
    {
        (TestWorld world, Entity body) = StartMatch(TestWorlds.Flat(), TestWorlds.NoSpawnProtectionConfig);
        using TestWorld _ = world;
        int seq = 0;

        for (int shot = 0; shot < 4; shot++)
        {
            StepWith(world, body, ref seq, InputButtons.FIRE, AIM_UP_LEFT);
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_UP_LEFT);
        }

        Assert.Equal(1, body.Get<Ammo>().Count);

        StepWith(world, body, ref seq, InputButtons.RELOAD, AIM_UP_LEFT);
        for (int t = 0; t < 2 * SimConfig.MORTAR_RELOAD_TICKS; t++)
        {
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_UP_LEFT);
        }

        Assert.Equal(3, body.Get<Ammo>().Count);

        StepWith(world, body, ref seq, InputButtons.FIRE, AIM_UP_LEFT);
        Assert.Equal(2, body.Get<Ammo>().Count);
        Assert.Equal(0, ReloadTicksLeft(world, body));

        for (int t = 0; t < 3 * SimConfig.MORTAR_RELOAD_TICKS; t++)
        {
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_UP_LEFT);
        }

        Assert.Equal(2, body.Get<Ammo>().Count);

        StepWith(world, body, ref seq, InputButtons.RELOAD, AIM_UP_LEFT);
        while (ReloadTicksLeft(world, body) > 0)
        {
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_UP_LEFT);
        }

        Assert.Equal(SimConfig.MORTAR_MAX_AMMO, body.Get<Ammo>().Count);
    }

    [Fact]
    public void ShellFallsInAnArc()
    {
        (TestWorld world, Entity body) = StartMatch(TestWorlds.Flat(), TestWorlds.NoSpawnProtectionConfig);
        using TestWorld _ = world;
        int seq = 0;

        StepWith(world, body, ref seq, InputButtons.FIRE, AIM_RIGHT);
        (Entity _, ShellSeq _, Position launchedAt, Velocity launchedSpeed) = ListShells(world)[0];

        for (int t = 0; t < 3; t++)
        {
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_RIGHT);
        }

        (Entity _, ShellSeq _, Position laterAt, Velocity laterSpeed) = ListShells(world)[0];
        Assert.True(laterAt.Value.X > launchedAt.Value.X, "keeps flying right");
        Assert.True(laterSpeed.Value.Y > launchedSpeed.Value.Y, "gravity bends the arc down");
    }

    [Fact]
    public void ImpactOnDestructible_CarvesAndReportsExplosion()
    {
        (TestWorld world, Entity body) = StartMatch(DestructibleFloor(), TestWorlds.NoSpawnProtectionConfig);
        using TestWorld _ = world;
        int seq = 0;
        Vec2 feet = body.Get<Position>().Value;

        StepWith(world, body, ref seq, InputButtons.FIRE, AIM_DOWN);

        Assert.Empty(ListShells(world));
        (Entity entity, Explosion explosion) = Assert.Single(world.ListHappenings<Explosion>());
        Assert.Equal(SimConfig.MORTAR_CARVE_RADIUS, explosion.Radius);
        Assert.Equal(body.FindTarget<Owner>()!.Value, entity.FindTarget<Actor>());
        Assert.Equal(0, explosion.CarveSeq);
        Vec2 impact = entity.Get<Position>().Value;
        Assert.True(Math.Abs(impact.X - feet.X) < 10 && impact.Y > feet.Y - 10,
            $"impact near the feet, got ({impact.X},{impact.Y})");
        Assert.Equal(TerrainMaterial.EMPTY, world.Terrain.Get((int)impact.X, (int)impact.Y));

        StepWith(world, body, ref seq, InputButtons.NONE, AIM_DOWN);
        Assert.Empty(world.ListHappenings<Explosion>());
    }

    [Fact]
    public void ImpactOnSolid_ExplodesWithoutCarving()
    {
        (TestWorld world, Entity body) = StartMatch(TestWorlds.Flat(), TestWorlds.NoSpawnProtectionConfig);
        using TestWorld _ = world;
        int seq = 0;
        List<Vec2> explosions = [];

        StepWith(world, body, ref seq, InputButtons.FIRE, AIM_DOWN);
        foreach ((Entity entity, Explosion _) in world.ListHappenings<Explosion>())
        {
            explosions.Add(entity.Get<Position>().Value);
        }

        for (int t = 0; t < 5 && ListShells(world).Count > 0; t++)
        {
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_DOWN);
            foreach ((Entity entity, Explosion _) in world.ListHappenings<Explosion>())
            {
                explosions.Add(entity.Get<Position>().Value);
            }
        }

        Assert.Empty(ListShells(world));
        Vec2 explosion = Assert.Single(explosions);
        Assert.Equal(TerrainMaterial.EMPTY, world.Terrain.Get((int)explosion.X, (int)explosion.Y));
        Assert.Equal(TerrainMaterial.SOLID, world.Terrain.Get((int)explosion.X, (int)explosion.Y + 1));
    }

    [Fact]
    public void ShellLeavingTheMapBottom_KeepsFlying()
    {
        TerrainMask terrain = new(400, 300, (_, _) => false, (_, _) => false);
        (TestWorld world, Entity body) = StartMatch(terrain, TestWorlds.NoSpawnProtectionConfig);
        using TestWorld _ = world;
        int seq = 0;

        StepWith(world, body, ref seq, InputButtons.FIRE, AIM_DOWN);
        Assert.Single(ListShells(world));

        for (int t = 0; t < SimConfig.TICK_RATE && ListShells(world)[0].B.Value.Y < terrain.Height; t++)
        {
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_DOWN);
        }

        (Entity _, ShellSeq _, Position position, Velocity _) = Assert.Single(ListShells(world));
        Assert.True(position.Value.Y >= terrain.Height);
        Assert.Empty(world.ListHappenings<Explosion>());
    }

    [Fact]
    public void ShellReachingMaxLifetime_DetonatesAtItsCurrentPosition()
    {
        MatchConfig config = new()
        {
            Rules = new ModeRules { SpawnImmunity = 0 },
            Combat = new Combat
            {
                MortarSpeed = 100,
                MortarGravity = 0,
            },
        };
        config.Clamp();
        (TestWorld world, Entity body) = StartMatch(TestWorlds.Flat(), config);
        using TestWorld _ = world;
        int seq = 0;

        StepWith(world, body, ref seq, InputButtons.FIRE, AIM_UP);
        List<(Entity Entity, Explosion Happening)> explosions = [];
        for (int t = 1; t <= SimConfig.MORTAR_MAX_LIFETIME_TICKS && ListShells(world).Count > 0; t++)
        {
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_UP);
            explosions.AddRange(world.ListHappenings<Explosion>());
        }

        Assert.Empty(ListShells(world));
        (Entity entity, Explosion explosion) = Assert.Single(explosions);
        Assert.Equal(body.FindTarget<Owner>()!.Value, entity.FindTarget<Actor>());
        Assert.Equal(0, explosion.CarveSeq);
        Assert.True(entity.Get<Position>().Value.Y < 0, "the long-lived upward shell should detonate above the map");
    }

    [Fact]
    public void SelfBlast_KillsAndRespawnsTheShooter()
    {
        (TestWorld world, Entity body) = StartMatch(DestructibleFloor(), TestWorlds.NoSpawnProtectionConfig);
        using TestWorld _ = world;
        int seq = 0;
        StepWith(world, body, ref seq, InputButtons.FIRE, AIM_UP);
        StepWith(world, body, ref seq, InputButtons.NONE, AIM_UP);
        Assert.Equal(SimConfig.MORTAR_MAX_AMMO - 1, body.Get<Ammo>().Count);

        StepWith(world, body, ref seq, InputButtons.FIRE, AIM_DOWN);

        Entity player = body.FindTarget<Owner>()!.Value;
        (Entity entity, Death _) = Assert.Single(world.ListHappenings<Death>());
        Assert.Equal(player, entity.FindTarget<Victim>());
        Assert.Equal(player, entity.FindTarget<Actor>());
        Assert.False(entity.Has<OwnGoal>());
        Assert.True(entity.Get<Position>().Value.Y > 200, "died near the floor");
        Assert.True(body.Get<RespawnTimer>().Until > world.Tick, "gibbed bodies lie dead for a while");

        for (int t = 0; t < SimConfig.RESPAWN_DELAY_TICKS; t++)
        {
            StepWith(world, body, ref seq, InputButtons.NONE, AIM_DOWN);
        }

        Assert.Equal(SimConfig.MORTAR_MAX_AMMO, body.Get<Ammo>().Count);
        Assert.True(body.Get<Position>().Value.Y < 200, $"respawned high up, got Y={body.Get<Position>().Value.Y}");
    }

    [Fact]
    public void DirectHit_ExplodesOnContact_KillsTheTarget_NotTheShooter()
    {
        using TestWorld world = new();
        world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat());
        Entity shooter = world.Join();
        Entity target = world.Join();
        Vec2 targetSpawn = target.Get<Position>().Value;
        int seq = 0;

        for (int t = 0; t < 90; t++)
        {
            world.Input(shooter, seq, new PlayerInput(InputButtons.NONE));
            world.Input(target, seq, new PlayerInput(InputButtons.RIGHT));
            seq++;
            world.Step();
        }

        Vec2 targetPosition = target.Get<Position>().Value;
        Assert.True(targetPosition.X > 320, $"target should be far right, got {targetPosition.X}");

        List<Entity> killed = [];
        for (int t = 0; t < 30 && killed.Count == 0; t++)
        {
            InputButtons fire = t == 0 ? InputButtons.FIRE : InputButtons.NONE;
            world.Input(shooter, seq, new PlayerInput(fire));
            world.Input(target, seq, new PlayerInput(InputButtons.NONE));
            seq++;
            world.Step();
            foreach ((Entity death, Death _) in world.ListHappenings<Death>())
            {
                killed.Add(death.FindTarget<Victim>()!.Value);
                Assert.Equal(shooter.FindTarget<Owner>()!.Value, death.FindTarget<Actor>());
            }
        }

        Assert.Equal([target.FindTarget<Owner>()!.Value], killed);

        for (int t = 0; t < SimConfig.RESPAWN_DELAY_TICKS; t++)
        {
            world.Input(shooter, seq, new PlayerInput(InputButtons.NONE));
            world.Input(target, seq, new PlayerInput(InputButtons.NONE));
            seq++;
            world.Step();
        }

        Assert.Equal(targetSpawn.X, target.Get<Position>().Value.X);
    }
}
