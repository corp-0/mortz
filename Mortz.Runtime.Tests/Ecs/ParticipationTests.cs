using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Server.Match;
using Mortz.Runtime.Tests.Core;
using Xunit;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class ParticipationTests : IDisposable
{
    private readonly TestWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public void ADeathHoldsItsViewThenSpectatesUntilTheRespawn()
    {
        Entity body = Start(respawnSeconds: 5, isSpectating: true);

        body.Set(new Health(0));
        _world.Step(ParticipationSystem.DEATH_VIEW_TICKS);
        Assert.True(body.Has<DeathView>());
        Assert.False(body.Has<Spectating>());

        _world.Step();
        Assert.True(body.Has<Spectating>());

        _world.Step(5 * SimConfig.TICK_RATE);
        Assert.False(body.Has<Dead>());
        Assert.False(body.Has<Spectating>());
        Assert.False(body.Has<DeathView>());
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void OnlyAReturnAtLeastThreeSecondsAwayIsWorthSpectating(int respawnSeconds, bool isSpectating)
    {
        Entity body = Start(respawnSeconds, isSpectating: true);

        body.Set(new Health(0));
        _world.Step(ParticipationSystem.DEATH_VIEW_TICKS + 1);

        Assert.Equal(isSpectating, body.Has<Spectating>());
    }

    [Fact]
    public void WithoutSpectatingTheDeathViewHoldsUntilTheRespawn()
    {
        Entity body = Start(respawnSeconds: 5, isSpectating: false);

        body.Set(new Health(0));
        _world.Step(4 * SimConfig.TICK_RATE);

        Assert.True(body.Has<Dead>());
        Assert.False(body.Has<Spectating>());
    }

    private Entity Start(int respawnSeconds, bool isSpectating)
    {
        MatchConfig config = new()
        {
            Rules = new ModeRules
            {
                EndCondition = new NoEndConditionRules(),
                Respawn = new FixedRespawnRules { Delay = respawnSeconds },
                SpectateDuringRespawn = isSpectating,
                SpawnImmunity = 0,
            },
        };
        _world.Match(config, TestWorlds.Flat());
        return _world.Join();
    }
}
