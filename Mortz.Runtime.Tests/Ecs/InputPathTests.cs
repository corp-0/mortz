using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Runtime.Tests.Core;
using Xunit;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class InputPathTests : IDisposable
{
    private const byte AIM_RIGHT = 0;
    private const byte AIM_UP = 192;
    private const byte AIM_UP_LEFT = 160;

    private readonly TestWorld _world = new();
    private readonly Entity _body;

    public InputPathTests()
    {
        _world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat());
        _body = _world.Join();
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public void AnOvertakenFirePressFiresAtItsOwnSeqAndAim()
    {
        Feed(0, Idle(AIM_UP));
        _world.Step();

        Feed(1, Fire(AIM_UP));
        Feed(2, new PlayerInput(InputButtons.FIRE, AIM_RIGHT));
        Feed(3, Idle(AIM_RIGHT));
        _world.Step(2);

        (Entity _, ShellSeq seq, Velocity velocity) = Assert.Single(_world.World.Query<ShellSeq, Velocity>());
        Assert.Equal(1, seq.Value);
        Assert.True(velocity.Value.Y < 0, $"the shell flies up, the aim at the click, not {velocity.Value}");
    }

    [Fact]
    public void AnOvertakenRopePressFliesTheHookAlongItsOwnAim()
    {
        Feed(0, Idle(AIM_UP));
        _world.Step();

        Feed(1, new PlayerInput(InputButtons.ROPE, AIM_UP));
        Feed(2, Idle(AIM_RIGHT));
        Feed(3, Idle(AIM_RIGHT));
        _world.Step();

        Entity hook = Assert.Single(_body.TargetedBy<Thrower>());
        Assert.True(hook.Get<Velocity>().Value.Y < 0);
        Assert.Equal(AIM_RIGHT, _body.Get<Aim>().Value);
    }

    [Fact]
    public void TwoClicksInOneBunchFireTwoShells()
    {
        Feed(0, Idle(AIM_UP));
        _world.Step();

        Feed(1, Fire(AIM_UP));
        Feed(2, Idle(AIM_UP));
        Feed(3, Fire(AIM_UP));
        _world.Step(2);

        Assert.Equal(2, _world.World.Query<ShellSeq>().Count);
    }

    [Fact]
    public void BunchedSequencesAreAllSimulatedAndTheAckNeverRunsAhead()
    {
        for (int seq = 0; seq < 10; seq++)
        {
            Feed(seq, Idle(AIM_UP_LEFT));
            _world.Step();
        }

        _world.Step(6);
        for (int seq = 10; seq <= 15; seq++)
        {
            Feed(seq, seq == 10 ? Fire(AIM_UP_LEFT) : Idle(AIM_UP_LEFT));
        }

        _world.Step();
        Assert.Equal(11, _body.Get<InputAck>().Seq);
        Assert.Equal(10, Assert.Single(_world.World.Query<ShellSeq>()).A.Value);

        _world.Step(4);
        Assert.Equal(15, _body.Get<InputAck>().Seq);
    }

    [Fact]
    public void AFireEdgeFloodSpawnsOneShellPerTick()
    {
        Feed(0, Idle(AIM_UP_LEFT));
        _world.Step();

        for (int seq = 1; seq <= 60; seq++)
        {
            Feed(seq, seq % 2 == 1 ? Fire(AIM_UP_LEFT) : Idle(AIM_UP_LEFT));
        }

        _world.Step();
        Assert.Single(_world.World.Query<ShellSeq>());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void FloodedSequencesBuyNoReloadRate(int perTick)
    {
        using InputPathTests honest = new();
        Assert.Equal(honest.TicksToRefill(perTick: 1), TicksToRefill(perTick));
    }

    private int TicksToRefill(int perTick)
    {
        int seq = 0;
        for (int shot = 0; shot < SimConfig.MORTAR_MAX_AMMO; shot++)
        {
            Feed(seq++, Fire(AIM_UP_LEFT));
            _world.Step();
            Feed(seq++, Idle(AIM_UP_LEFT));
            _world.Step();
        }

        int ticks = 0;
        while (_body.Get<Ammo>().Count < SimConfig.MORTAR_MAX_AMMO)
        {
            for (int i = 0; i < perTick; i++)
            {
                Feed(seq++, Idle(AIM_UP_LEFT));
            }

            _world.Step();
            ticks++;
            Assert.True(ticks < 100 * SimConfig.INPUT_BURST_SEQS, "the magazine never refilled");
        }

        return ticks;
    }

    private void Feed(int seq, PlayerInput input) => _world.Input(_body, seq, input);

    private static PlayerInput Fire(byte aim) => new(InputButtons.FIRE, aim);

    private static PlayerInput Idle(byte aim) => new(InputButtons.NONE, aim);
}
