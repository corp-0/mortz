using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Runtime.Tests.Core;
using Xunit;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class InputDrainTests : IDisposable
{
    private readonly TestWorld _world = new();
    private readonly Entity _body;

    public InputDrainTests()
    {
        _world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat());
        _body = _world.Join();
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public void AppliesInputsInSequenceOrder_OnePerTick()
    {
        Feed(1, InputButtons.JUMP);
        Feed(0, InputButtons.LEFT);

        _world.Step();
        Assert.Equal(InputButtons.LEFT, GetApplied());
        Assert.Equal(0, GetAck());
        _world.Step();
        Assert.Equal(InputButtons.JUMP, GetApplied());
        Assert.Equal(1, GetAck());
    }

    [Fact]
    public void Starvation_RepeatsLastInputWithoutAdvancingAck()
    {
        Feed(0, InputButtons.RIGHT);
        _world.Step();

        _world.Step();
        Assert.Equal(InputButtons.RIGHT, GetApplied());
        Assert.Equal(0, GetAck());
    }

    [Fact]
    public void Gap_SkipsToNextAvailableSequence()
    {
        Feed(0, InputButtons.LEFT);
        _world.Step();
        Feed(5, InputButtons.JUMP);

        _world.Step();
        Assert.Equal(InputButtons.JUMP, GetApplied());
        Assert.Equal(5, GetAck());
    }

    [Fact]
    public void StaleAndDuplicateInputs_AreIgnored()
    {
        Feed(3, InputButtons.RIGHT);
        _world.Step();
        Feed(3, InputButtons.LEFT);
        Feed(1, InputButtons.LEFT);

        _world.Step();
        Assert.Equal(InputButtons.RIGHT, GetApplied());
    }

    [Fact]
    public void Backlog_IsBoundedSoItCannotAddPermanentLatency()
    {
        for (int seq = 0; seq < 20; seq++)
        {
            Feed(seq, (InputButtons)(seq % 8));
        }

        _world.Step(20);
        Assert.Equal(SimConfig.INPUT_BURST_SEQS - 1, GetAck());
        Assert.Equal(0, CountPending());
    }

    [Fact]
    public void Backlog_DrainsToOneBufferedInput_ThenStaysThere()
    {
        for (int seq = 0; seq < 3; seq++)
        {
            Feed(seq, InputButtons.NONE);
        }

        for (int seq = 3; seq < 8; seq++)
        {
            Feed(seq, InputButtons.NONE);
            _world.Step();
        }

        Assert.Equal(1, CountPending());
        Assert.Equal(6, GetAck());
    }

    [Fact]
    public void Drain_CarriesTheOvertakenButtons_IntoTheAppliedInput()
    {
        Feed(0, InputButtons.LEFT);
        Feed(1, InputButtons.RIGHT);
        Feed(2, InputButtons.JUMP);

        _world.Step();
        Assert.Equal(InputButtons.LEFT | InputButtons.RIGHT, GetApplied());
        Assert.Equal(1, GetAck());
        Assert.Equal(1, CountPending());
        _world.Step();
        Assert.Equal(InputButtons.JUMP, GetApplied());
    }

    [Fact]
    public void OneTick_ConsumesAtMostTheCap_HoweverLongTheBacklog()
    {
        for (int seq = 0; seq < 200; seq++)
        {
            Feed(seq, InputButtons.NONE);
        }

        _world.Step();

        int consumed = _body.Get<InputFrame>().Consumed.Length;
        Assert.True(consumed <= SimConfig.MAX_INPUTS_PER_TICK, $"one tick consumed {consumed} inputs");
    }

    private void Feed(int seq, InputButtons buttons) => _world.Input(_body, seq, new PlayerInput(buttons));

    private InputButtons GetApplied() => _body.Get<InputFrame>().Applied.Buttons;

    private int GetAck() => _body.Get<InputAck>().Seq;

    private int CountPending() => _body.Find<InputBacklog>()?.Pending.Length ?? 0;
}
