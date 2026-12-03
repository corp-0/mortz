using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Xunit;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class ChatTests : IDisposable
{
    private readonly TestWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Fact]
    public void ALineGoesOutSanitizedFromItsSenderAndASlashLineNeverGoesOut()
    {
        _world.Session();
        Entity alice = _world.Connect("alice");
        _world.Step();

        Assert.Null(_world.Issue(alice, new SendChat("  hello\r\n‮  ")));
        Assert.NotNull(_world.Issue(alice, new SendChat("/admin hunter2")));

        (Entity line, Said said) = Assert.Single(_world.ListHappenings<Said>());
        Assert.Equal("hello", said.Text);
        Assert.Equal(alice, line.GetTarget<Speaker>());
    }

    [Fact]
    public void ChatLinesAndRollsShareOneBudgetThatRefills()
    {
        using LoopbackRig rig = new();
        LoopbackRig.RigClient alice = rig.Join("alice");
        int heard = 0;
        rig.Host.AfterStep = world => heard += world.Query<Said>().Count + world.Query<Rolled>().Count;

        for (int i = 0; i < 4; i++)
        {
            alice.Session.Send(new SendChat($"line {i}"));
        }
        alice.Session.Send(new RollDice());
        alice.Session.Send(new RollDice());
        alice.Session.Send(new SendChat("over budget"));
        rig.Step(5);
        Assert.Equal(5, heard);

        rig.Step(SimConfig.TICK_RATE);
        alice.Session.Send(new SendChat("refilled"));
        rig.Step(5);
        Assert.Equal(6, heard);
    }
}
