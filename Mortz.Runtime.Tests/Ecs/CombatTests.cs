using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Teams;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Helpers;
using Mortz.Runtime.Tests.Core;
using Xunit;
using Death = Mortz.Core.Components.Death;
using Explosion = Mortz.Core.Components.Explosion;
using ModeRules = Mortz.Core.Match.Configuration.ModeRules;

namespace Mortz.Runtime.Tests.Ecs;

public class HealthTests : IDisposable
{
    private const byte AIM_DOWN = 64;
    private static readonly SpawnPoint[] _spawnPoints =
    [
        new(new Vec2(91, 250)),
        new(new Vec2(62, 250)),
        new(new Vec2(212, 250)),
    ];

    private readonly TestWorld _world = new();
    private readonly Entity _shooter;
    private readonly Entity _victim;
    private readonly Entity _backup;
    private int _seq;

    public HealthTests()
    {
        _world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat(), _spawnPoints);
        _shooter = _world.Join();
        _victim = _world.Join();
        _backup = _world.Join();
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public void NewPlayer_SpawnsWithFullHealth()
    {
        Assert.Equal(SimConfig.MAX_HEALTH, _shooter.Get<Health>().Value);
    }

    [Fact]
    public void GrazesChipHealth_DamageSticks_TheCrossingShotKills_CorpseIsUntouchable()
    {
        Step(60, InputButtons.NONE);
        Assert.InRange(_victim.Get<Position>().Value.X, 23, 26);

        bool victimDied = false;
        for (int shot = 0; shot < 5 && !victimDied; shot++)
        {
            WalkShooterIntoPlace();
            int healthBefore = _victim.Get<Health>().Value;
            Vec2 victimBefore = _victim.Get<Position>().Value;

            Step(1, InputButtons.FIRE);
            (Entity explosion, Explosion _) = Assert.Single(_world.ListHappenings<Explosion>());
            int expected = Blast.FindDamage(victimBefore, explosion.Get<Position>().Value,
                TestWorlds.NoSpawnProtectionConfig.Combat.ToSnapshot());
            Assert.InRange(expected, SimConfig.BLAST_EDGE_DAMAGE, SimConfig.MORTAR_DAMAGE - 1);

            victimDied = ListKilledPlayers().Contains(_victim.FindTarget<Owner>()!.Value);
            if (victimDied)
            {
                Assert.True(healthBefore <= expected + 2,
                    $"died at {healthBefore} hp to a {expected} damage graze");
                continue;
            }

            int health = _victim.Get<Health>().Value;
            Assert.InRange(health, healthBefore - expected - 2, healthBefore - expected + 2);

            Step(SimConfig.RESPAWN_DELAY_TICKS + 30, InputButtons.NONE);
            Assert.Equal(health, _victim.Get<Health>().Value);
        }

        Assert.True(victimDied, "repeated grazes must finish the victim");
        Assert.Equal(0, _victim.Get<Health>().Value);
        Assert.Equal(SimConfig.RESPAWN_DELAY_TICKS, CountRespawnTicks(_victim));

        WalkBackupIntoPlace();
        Step(1, InputButtons.NONE, InputButtons.FIRE);
        Assert.Equal([_backup.FindTarget<Owner>()!.Value], ListKilledPlayers());
        Assert.Equal(0, _victim.Get<Health>().Value);
        Assert.True(CountRespawnTicks(_victim) > 0, "the blast must not restart or cancel the corpse");

        Step(SimConfig.RESPAWN_DELAY_TICKS, InputButtons.NONE);
        Assert.Equal(SimConfig.MAX_HEALTH, _victim.Get<Health>().Value);
        Assert.Equal(0, CountRespawnTicks(_victim));
    }

    [Fact]
    public void Death_LeavesAFrozenCorpseForTheDelay_ThenRespawns()
    {
        _world.Input(_shooter, 0, new PlayerInput(InputButtons.FIRE, AIM_DOWN));
        _world.Step();

        Vec2 corpse = _shooter.Get<Position>().Value;
        Assert.Equal(0, _shooter.Get<Health>().Value);
        Assert.Equal(SimConfig.RESPAWN_DELAY_TICKS, CountRespawnTicks(_shooter));
        Assert.Equal(Vec2.Zero, _shooter.Get<Velocity>().Value);

        for (int t = 1; t < SimConfig.RESPAWN_DELAY_TICKS; t++)
        {
            _world.Input(_shooter, t, new PlayerInput(InputButtons.RIGHT | InputButtons.JUMP));
            _world.Step();
        }

        Assert.Equal(corpse, _shooter.Get<Position>().Value);
        Assert.Equal(1, CountRespawnTicks(_shooter));

        _world.Input(_shooter, SimConfig.RESPAWN_DELAY_TICKS, new PlayerInput(InputButtons.NONE));
        _world.Step();
        Assert.Equal(0, CountRespawnTicks(_shooter));
        Assert.Equal(SimConfig.MAX_HEALTH, _shooter.Get<Health>().Value);
        Assert.Equal(SimConfig.MORTAR_MAX_AMMO, _shooter.Get<Ammo>().Count);
    }

    private int CountRespawnTicks(Entity body)
    {
        if (body.TryGet(out RespawnTimer timer))
            return timer.Until - _world.Tick;
        return 0;
    }

    private List<Entity> ListKilledPlayers()
    {
        List<Entity> killed = [];
        foreach ((Entity death, Death _) in _world.ListHappenings<Death>())
        {
            killed.Add(death.FindTarget<Victim>()!.Value);
        }

        return killed;
    }

    private void WalkShooterIntoPlace()
    {
        Step(3, InputButtons.LEFT);
        Step(30, InputButtons.NONE);
        Assert.InRange(_shooter.Get<Position>().Value.X, 78, 87);
    }

    private void WalkBackupIntoPlace()
    {
        for (int t = 0; t < 120 && _backup.Get<Position>().Value.X > 85; t++)
        {
            Step(1, InputButtons.NONE, InputButtons.LEFT);
        }

        Step(20, InputButtons.NONE);
        Assert.InRange(_backup.Get<Position>().Value.X, 45, 88);
    }

    private void Step(int ticks, InputButtons shooterButtons, InputButtons backupButtons = InputButtons.NONE)
    {
        for (int t = 0; t < ticks; t++)
        {
            _world.Input(_shooter, _seq, new PlayerInput(shooterButtons, AIM_DOWN));
            _world.Input(_victim, _seq, new PlayerInput(InputButtons.LEFT));
            _world.Input(_backup, _seq, new PlayerInput(backupButtons, AIM_DOWN));
            _seq++;
            _world.Step();
        }
    }
}

public class ParryTests
{
    private const int FIRE_TICK = 5;
    private static readonly SpawnPoint[] _spawnPoints =
    [
        new(new Vec2(241, 250)),
        new(new Vec2(130, 250)),
    ];

    private static void RunExchange(TestWorld world, Entity parrier, Entity shooter, Func<bool> isDone, int maxTicks)
    {
        for (int t = 0; t < maxTicks && !isDone(); t++)
        {
            world.Input(parrier, t, new PlayerInput(t >= FIRE_TICK ? InputButtons.PARRY : InputButtons.NONE));
            world.Input(shooter, t, new PlayerInput(t == FIRE_TICK ? InputButtons.FIRE : InputButtons.NONE));
            world.Step();
        }
    }

    [Fact]
    public void ActiveBubble_DeflectsShell_AndRefundsCooldown()
    {
        using TestWorld world = new();
        world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat(), _spawnPoints);
        Entity parrier = world.Join();
        Entity shooter = world.Join();

        RunExchange(world, parrier, shooter, () => IsShellDeflectedBack(world), 60);

        (Entity shell, ShellSeq _, Velocity velocity) = Assert.Single(world.World.Query<ShellSeq, Velocity>());
        Assert.Equal(-TestWorlds.NoSpawnProtectionConfig.Combat.MortarSpeed, velocity.Value.X);
        Assert.Equal(parrier.FindTarget<Owner>()!.Value, shell.FindTarget<Actor>());
        Assert.Equal(shooter.FindTarget<Owner>()!.Value, shell.FindTarget<Shooter>());
        Assert.True(shell.Has<Deflected>());

        Assert.False(parrier.Has<ParryCooldown>());
        Assert.True(parrier.Has<ParryWindow>());
        Assert.Equal(TestWorlds.Stats.MaxHealth, parrier.Get<Health>().Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeflectedShell_FliesBack_AndOwnsTheShooter(bool isParrierLeaving)
    {
        using TestWorld world = new();
        world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat(), _spawnPoints);
        Entity parrier = world.Join();
        Entity shooter = world.Join();
        Entity parrierPlayer = parrier.FindTarget<Owner>()!.Value;

        int deathTick = -1;
        for (int t = 0; t < 120 && deathTick < 0; t++)
        {
            world.Input(parrier, t, new PlayerInput(t >= FIRE_TICK ? InputButtons.PARRY : InputButtons.NONE));
            world.Input(shooter, t, new PlayerInput(t == FIRE_TICK ? InputButtons.FIRE : InputButtons.NONE));
            world.Step();
            if (shooter.Has<Dead>())
                deathTick = world.Tick;
            if (isParrierLeaving && parrierPlayer.Exists && world.World.Query<Deflected>().Count > 0)
                world.Disconnect(parrierPlayer);
        }

        Assert.True(deathTick >= 0);
        Assert.True(shooter.Has<RespawnTimer>());

        (Entity death, Death _) = Assert.Single(world.ListHappenings<Death>());
        Assert.Equal(shooter.FindTarget<Owner>()!.Value, death.FindTarget<Victim>());
        Assert.True(death.Has<OwnGoal>());
        if (isParrierLeaving)
        {
            Assert.False(parrierPlayer.Exists);
            Assert.Null(death.FindTarget<Actor>());
            return;
        }

        Assert.Equal(TestWorlds.Stats.MaxHealth, parrier.Get<Health>().Value);
        Assert.Equal(parrierPlayer, death.FindTarget<Actor>());
    }

    [Fact]
    public void WhiffedParry_PaysTheFullCooldown_AndBlocksTheNextPress()
    {
        using TestWorld world = new();
        world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat());
        Entity body = world.Join();

        world.Input(body, 0, new PlayerInput(InputButtons.PARRY));
        world.Step();
        Assert.Equal(TestWorlds.Stats.ParryWindowTicks, body.Get<ParryWindow>().Until - world.Tick);
        Assert.Equal(TestWorlds.Stats.ParryCooldownTicks, body.Get<ParryCooldown>().Until - world.Tick);

        int t = 1;
        for (; t <= SimConfig.PARRY_WINDOW_TICKS; t++)
        {
            world.Input(body, t, new PlayerInput(InputButtons.NONE));
            world.Step();
        }

        Assert.False(body.Has<ParryWindow>());
        Assert.Equal(SimConfig.PARRY_COOLDOWN_TICKS - SimConfig.PARRY_WINDOW_TICKS,
            body.Get<ParryCooldown>().Until - world.Tick);

        world.Input(body, t, new PlayerInput(InputButtons.PARRY));
        world.Step();
        Assert.False(body.Has<ParryWindow>());
    }

    private static bool IsShellDeflectedBack(TestWorld world)
    {
        IReadOnlyList<(Entity Entity, ShellSeq A, Velocity B)> shells = world.World.Query<ShellSeq, Velocity>();
        return shells.Count == 1 && shells[0].B.Value.X < 0;
    }
}

public class FriendlyFireTests : IDisposable
{
    private const byte AIM_DOWN = 64;
    private static readonly SpawnPoint[] _spawnPoints =
    [
        new(new Vec2(91, 250), Team.BLUE),
        new(new Vec2(62, 250), Team.BLUE),
        new(new Vec2(62, 250), Team.RED),
    ];

    private readonly TestWorld _world = new();
    private Entity _shooter;
    private Entity _victim;
    private int _seq;

    public void Dispose() => _world.Dispose();

    [Fact]
    public void FriendlyFireOff_SparesTheTeammate_NeverTheShooter()
    {
        Setup(friendlyFire: false, shooterTeam: Team.BLUE, victimTeam: Team.BLUE);
        FireTheGrazeShot();

        List<Entity> killed = [];
        foreach ((Entity death, Death _) in _world.ListHappenings<Death>())
        {
            killed.Add(death.FindTarget<Victim>()!.Value);
        }

        Assert.Equal([_shooter.FindTarget<Owner>()!.Value], killed);
        Assert.Equal(SimConfig.MAX_HEALTH, _victim.Get<Health>().Value);
    }

    [Fact]
    public void FriendlyFireOff_StillHurtsEnemies()
    {
        Setup(friendlyFire: false, shooterTeam: Team.BLUE, victimTeam: Team.RED);
        FireTheGrazeShot();

        Assert.True(_victim.Get<Health>().Value < SimConfig.MAX_HEALTH, "an enemy graze must hurt");
    }

    [Fact]
    public void Team_SurvivesRespawn()
    {
        Setup(friendlyFire: true, shooterTeam: Team.BLUE, victimTeam: Team.RED);
        FireTheGrazeShot();

        Step(SimConfig.RESPAWN_DELAY_TICKS + 1, InputButtons.NONE);
        Assert.False(_shooter.Has<RespawnTimer>());
        Assert.True(!_shooter.Has<Dead>());
        Assert.Equal(Team.BLUE, _shooter.FindTarget<Owner>()!.Value.GetTarget<Squad>().Get<TeamSide>().Value);
    }

    private void Setup(bool friendlyFire, Team shooterTeam, Team victimTeam)
    {
        MatchConfig config = new()
        {
            Rules = new ModeRules { Teams = true, FriendlyFire = friendlyFire, SpawnImmunity = 0 },
        };
        _world.Match(config, TestWorlds.Flat(), _spawnPoints);
        _shooter = _world.Join(shooterTeam);
        _victim = _world.Join(victimTeam);
    }

    private void FireTheGrazeShot()
    {
        Step(60, InputButtons.NONE);
        Assert.InRange(_victim.Get<Position>().Value.X, 23, 26);
        Step(3, InputButtons.LEFT);
        Step(30, InputButtons.NONE);
        Assert.InRange(_shooter.Get<Position>().Value.X, 78, 87);

        Vec2 victimBefore = _victim.Get<Position>().Value;
        Step(1, InputButtons.FIRE);
        (Entity explosion, Explosion _) = Assert.Single(_world.ListHappenings<Explosion>());
        Assert.True(
            Blast.FindDamage(victimBefore, explosion.Get<Position>().Value, _world.FindMatch()!.Value.Get<CombatSetting>().Value) > 0,
            "setup guard: the blast must reach the victim");
    }

    private void Step(int ticks, InputButtons shooterButtons)
    {
        for (int t = 0; t < ticks; t++)
        {
            _world.Input(_shooter, _seq, new PlayerInput(shooterButtons, AIM_DOWN));
            _world.Input(_victim, _seq, new PlayerInput(InputButtons.LEFT));
            _seq++;
            _world.Step();
        }
    }
}
