using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Xunit;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class CheatTests : IDisposable
{
    private readonly TestWorld _world = new();
    private readonly Entity _session;
    private readonly Entity _admin;
    private readonly Entity _guest;

    public CheatTests()
    {
        _session = _world.Session();
        _admin = _world.Connect("admin");
        _admin.Set(new Admin());
        _guest = _world.Connect("guest");
        _world.Step();
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public void ARefusedCommandLeavesNoTraceButItsAnswer()
    {
        _session.Set(new CheatRules());
        _world.World.TakeDirty();
        string before = WorldDump.Of(_world.World);

        Assert.NotNull(_world.Issue(_admin, Rename(_admin, "{\"Value\": 5}")));

        (Entity answer, CommandRefused _) = Assert.Single(_world.ListHappenings<CommandRefused>());
        Assert.Equal(before + WorldDump.Of(answer), WorldDump.Of(_world.World));
        Assert.Equal([answer.Id], _world.World.TakeDirty().Entities);
    }

    [Fact]
    public void CheatsNeedTheRulesOnAndAnAdmin()
    {
        SetComponent rename = Rename(_admin, "{\"Value\": \"renamed\"}");

        Assert.NotNull(_world.Issue(_admin, rename));
        _session.Set(new CheatRules());
        Assert.NotNull(_world.Issue(_guest, rename));
        Assert.Equal("admin", _admin.Get<PlayerName>().Value);
        Assert.Empty(_world.ListHappenings<CheatUsed>());

        Assert.Null(_world.Issue(_admin, rename));
        Assert.Equal("renamed", _admin.Get<PlayerName>().Value);
        Assert.Single(_world.ListHappenings<CheatUsed>());
    }

    private static SetComponent Rename(Entity player, string json) =>
        new(player.Id, new HeldComponent(nameof(PlayerName)), new ComponentFields(json));
}
