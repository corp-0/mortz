using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Runtime.Tests.Core;
using Xunit;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class InputAdmissionTests : IDisposable
{
    private readonly TestWorld _world = new();
    private readonly Entity _body;

    public InputAdmissionTests()
    {
        _world.Match(TestWorlds.NoSpawnProtectionConfig, TestWorlds.Flat());
        _body = _world.Join();
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public void HonestRate_IsNeverRefused()
    {
        for (int tick = 0; tick < 600; tick++)
        {
            Feed(tick);
            _world.Step();
            Assert.Equal(tick, GetAck());
        }
    }

    [Fact]
    public void RedundantResends_CostNothing()
    {
        for (int tick = 0; tick < 600; tick++)
        {
            for (int seq = Math.Max(0, tick - 3); seq <= tick; seq++)
            {
                Feed(seq);
            }

            _world.Step();
            Assert.Equal(tick, GetAck());
        }
    }

    [Fact]
    public void ABunchTheSizeOfTheAllowance_IsAdmittedWhole()
    {
        for (int seq = 0; seq <= SimConfig.INPUT_BURST_SEQS; seq++)
        {
            Feed(seq);
        }

        _world.Step(SimConfig.INPUT_BURST_SEQS);

        Assert.Equal(SimConfig.INPUT_BURST_SEQS - 1, GetAck());
    }

    [Fact]
    public void ARefusedSequence_IsTakenOnItsResend()
    {
        for (int seq = 0; seq <= SimConfig.INPUT_BURST_SEQS; seq++)
        {
            Feed(seq);
        }

        _world.Step();
        Feed(SimConfig.INPUT_BURST_SEQS);
        _world.Step(SimConfig.INPUT_BURST_SEQS);

        Assert.Equal(SimConfig.INPUT_BURST_SEQS, GetAck());
    }

    [Fact]
    public void AWatermarkJump_DoesNotMakeBackfillFree()
    {
        Feed(1_000_000);
        for (int seq = 0; seq < 100; seq++)
        {
            Feed(seq);
        }

        _world.Step();

        Assert.Equal(SimConfig.INPUT_BURST_SEQS - SimConfig.MAX_INPUTS_PER_TICK, CountPending());
    }

    [Fact]
    public void AStarvedTick_ConsumesNothing()
    {
        Feed(0);
        _world.Step();

        _world.Step();

        Assert.Empty(_body.Get<InputFrame>().Consumed);
    }

    [Fact]
    public void AdversarialPacing_NeverOutrunsOnePerTickPlusTheAllowance()
    {
        Random rng = new(7);
        int seq = 0;
        int consumedTotal = 0;

        for (int tick = 0; tick < 1000; tick++)
        {
            int sent = rng.Next(0, 9);
            for (int i = 0; i < sent; i++)
            {
                Feed(seq++);
            }

            _world.Step();
            consumedTotal += _body.Get<InputFrame>().Consumed.Length;
            int pending = CountPending();
            Assert.True(pending <= SimConfig.INPUT_BURST_SEQS + SimConfig.MAX_INPUTS_PER_TICK,
                $"pending {pending} at tick {tick}");
        }

        Assert.True(consumedTotal <= 1000 + SimConfig.INPUT_BURST_SEQS,
            $"consumed {consumedTotal} inputs across 1000 ticks");
    }

    private void Feed(int seq) => _world.Input(_body, seq, new PlayerInput(InputButtons.NONE));

    private int GetAck() => _body.Get<InputAck>().Seq;

    private int CountPending() => _body.Find<InputBacklog>()?.Pending.Length ?? 0;
}
