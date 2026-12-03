using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Helpers;
using Mortz.Core.Terrain;
using Mortz.Runtime.Tests.Core;
using Xunit;
using RigClient = Mortz.Runtime.Tests.Ecs.LoopbackRig.RigClient;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class ReplicationTests : IDisposable
{
    private const byte AIM_DOWN = 64;
    private const byte AIM_UP = 192;
    private const byte AIM_UP_LEFT = 160;
    private const float PARRY_REACH = 200;

    private readonly LoopbackRig _rig = new();
    private int _serverDeflections;

    public void Dispose() => _rig.Dispose();

    [Fact]
    public void AReplicaConvergesOnTheServer()
    {
        _rig.StateLoss = 0.2;
        _rig.StateJitter = 3;
        RigClient alice = _rig.Join("alice");
        RigClient bob = _rig.Join("bob");
        EditRulesAsAdmin(alice);
        _rig.StartMatch();

        Play(alice, bob, ticks: 600);
        Assert.Contains(_rig.ServerWorld.Query<DeathCount>(), row => row.A.Value > 0);
        Assert.True(_serverDeflections > 0, "sanity: a parry deflected a shell");

        _rig.Freeze();
        SettleShells();
        _rig.Settle(90);
        _rig.Drain();
        string server = LoopbackRig.DumpReplicated(_rig.ServerWorld);
        Assert.Equal(server, LoopbackRig.DumpReplicated(alice.Session.World));
        Assert.Equal(server, LoopbackRig.DumpReplicated(bob.Session.World));
        byte[] terrain = _rig.ServerWorld.Terrain!.SerializeRemoved();
        Assert.Equal(terrain, alice.Session.World.Terrain!.SerializeRemoved());
        Assert.Equal(terrain, bob.Session.World.Terrain!.SerializeRemoved());
    }

    [Fact]
    public void ALateJoinerSeesWhatAnEarlyJoinerSees()
    {
        RigClient alice = _rig.Join("alice");
        RigClient bob = _rig.Join("bob");
        _rig.StartMatch();
        Play(alice, bob, ticks: 300);
        Assert.True(CountRemoved(_rig.ServerWorld.Terrain!) > 0, "sanity: the floor got carved");

        RigClient carol = _rig.Join("carol");
        Play(alice, bob, ticks: 300);

        _rig.Freeze();
        _rig.Settle(90);
        _rig.Drain();
        Assert.Equal(LoopbackRig.DumpReplicated(alice.Session.World), LoopbackRig.DumpReplicated(carol.Session.World));
        Assert.Equal(alice.Session.World.Terrain!.SerializeRemoved(), carol.Session.World.Terrain!.SerializeRemoved());
        Assert.Equal(_rig.ServerWorld.Terrain!.SerializeRemoved(), carol.Session.World.Terrain!.SerializeRemoved());
    }

    [Fact]
    public void PredictionAgreesWithTheServer()
    {
        _rig.UpDelay = 3;
        _rig.DownDelay = 3;
        RigClient alice = _rig.Join("alice");
        _rig.StartMatch();
        BodyState? before = null;
        int compared = 0;
        _rig.BeforeDelivery = client => before = Read(client);
        _rig.AfterDelivery = client =>
        {
            if (before is not { } predicted || Read(client) is not { } replayed)
                return;
            Assert.Equal(predicted, replayed);
            compared++;
        };

        for (int t = 0; t < 400; t++)
        {
            alice.Input = Walk(t);
            _rig.Step();
        }

        Assert.True(compared > 300, $"sanity: compared {compared} updates");
    }

    private void EditRulesAsAdmin(RigClient admin)
    {
        admin.Session.ClaimAdmin(LoopbackRig.PASSWORD);
        for (int i = 0; i < 30 && admin.Session.Player?.Has<Admin>() != true; i++)
        {
            _rig.Step();
        }

        Assert.True(admin.ServerPlayer.Has<Admin>(), "sanity: the claim went through");
        MatchConfig rules = TestWorlds.NoSpawnProtectionConfig.ToSnapshot().ToMutable();
        rules.Combat.MaxHealth = 150;
        rules.Combat.ParryCooldown = 0.5f;
        rules.Combat.ParryRadius = 120;
        admin.Session.Send(new EditRules([.. rules.ToBytes()]));
        admin.Session.Send(new SendChat("rules changed"));
        _rig.Step(10);
    }

    private void Play(RigClient alice, RigClient bob, int ticks)
    {
        for (int t = 0; t < ticks; t++)
        {
            alice.Input = Fight(t, AIM_DOWN);
            bob.Input = Fight(t + 17, AIM_UP_LEFT);
            if (IsShellClosingIn(bob))
                bob.Input = bob.Input with { Buttons = bob.Input.Buttons | InputButtons.PARRY };
            if (IsShellClosingIn(alice))
                alice.Input = alice.Input with { Buttons = alice.Input.Buttons | InputButtons.PARRY };
            if (t == 100)
                alice.Session.Send(new SendChat("hello"));
            if (t == 150)
                bob.Session.Send(new RollDice());
            if (t == 250 && bob.FindBody() is { } body)
                alice.Session.Send(new SetComponent(body.Id, new HeldComponent(nameof(Health)),
                    new ComponentFields("{\"Value\": 1}")));
            _rig.Step();
            _serverDeflections += _rig.ServerWorld.Query<Deflection>().Count;
        }

        alice.Input = default;
        bob.Input = default;
    }

    private void SettleShells()
    {
        for (int t = 0; t < SimConfig.MORTAR_MAX_LIFETIME_TICKS && _rig.ServerWorld.Query<ShellSeq>().Count > 0; t++)
        {
            _rig.Step();
        }
    }

    private bool IsShellClosingIn(RigClient client)
    {
        if (client.ServerPlayer.Body is not { } body || !body.TryGet(out Position feet))
            return false;
        Vec2 center = BodyShape.FindCenter(feet.Value);
        foreach ((Entity shell, ShellSeq _, Position position, Velocity velocity) in
                 _rig.ServerWorld.Query<ShellSeq, Position, Velocity>())
        {
            if (shell.FindTarget<Shooter>() == client.ServerPlayer)
                continue;
            Vec2 toCenter = center - position.Value;
            if (toCenter.LengthSquared() > PARRY_REACH * PARRY_REACH)
                continue;
            if (Vec2.Dot(velocity.Value, toCenter) > 0)
                return true;
        }

        return false;
    }

    private static PlayerInput Fight(int t, byte aim)
    {
        InputButtons buttons = (t / 40) % 2 == 0 ? InputButtons.RIGHT : InputButtons.LEFT;
        if (t % 23 == 0)
            buttons |= InputButtons.JUMP;
        if (t % 50 == 5)
            buttons |= InputButtons.FIRE;
        if (t % 90 == 45)
            buttons |= InputButtons.ROPE;
        return new PlayerInput(buttons, t % 90 == 45 ? AIM_UP : aim);
    }

    private static PlayerInput Walk(int t)
    {
        InputButtons buttons = (t / 40) % 2 == 0 ? InputButtons.RIGHT : InputButtons.LEFT;
        if (t % 20 == 0)
            buttons |= InputButtons.JUMP;
        if (t % 70 == 10)
            buttons |= InputButtons.DASH;
        if (t % 100 == 50)
            buttons |= InputButtons.ROPE;
        return new PlayerInput(buttons, AIM_UP);
    }

    private static BodyState? Read(RigClient client)
    {
        if (client.FindBody() is not { } body || !body.Has<Position>())
            return null;
        Vec2? hook = null;
        if (body.FindTargetedBy<Thrower>() is { } hookEntity)
            hook = hookEntity.Get<Position>().Value;

        return new BodyState(body.Get<Position>().Value, body.Get<Velocity>().Value, body.Has<Grounded>(),
            body.Get<JumpsLeft>().Count, body.Has<DashCooldown>(), hook);
    }

    private static int CountRemoved(TerrainMask terrain)
    {
        int count = 0;
        for (int x = 0; x < terrain.Width; x++)
        {
            for (int y = 0; y < terrain.Height; y++)
            {
                if (terrain.WasRemoved(x, y))
                    count++;
            }
        }

        return count;
    }

    private readonly record struct BodyState(
        Vec2 Position,
        Vec2 Velocity,
        bool IsGrounded,
        int JumpsLeft,
        bool IsDashCooling,
        Vec2? Hook);
}
