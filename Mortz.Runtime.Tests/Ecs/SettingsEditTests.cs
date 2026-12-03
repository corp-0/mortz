using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Xunit;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class SettingsEditTests : IDisposable
{
    private readonly TestWorld _world = new();
    private readonly Entity _session;
    private readonly Entity _admin;

    public SettingsEditTests()
    {
        _session = _world.Session(map: TestWorld.CreateMap("arena", "Arena"));
        _world.AddMode("deathmatch", "Deathmatch", new MatchConfig());
        _world.AddMode("teamdeathmatch", "Team Deathmatch", new MatchConfig { Rules = new ModeRules { Teams = true } });
        _world.AddMode("deadlock", "Deadlock", ObjectiveTests.Config());
        _admin = _world.Connect("admin");
        _admin.Set(new Admin());
        _world.Step();
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public void DeadlockNeedsAMapWithControlZonesBeforeAndAfterItIsChosen()
    {
        _world.AddMap(TestWorld.CreateMap("duel", "Control", ObjectiveTests.Zones()));
        MatchConfigSnapshot original = TestWorld.ReadConfig(_session);

        Assert.NotNull(_world.Issue(_admin, new EditMode("deadlock")));
        Assert.NotNull(_world.Issue(_admin, new EditRules([.. ObjectiveTests.Config().ToBytes()])));
        Assert.Equal(original, TestWorld.ReadConfig(_session));

        Assert.Null(_world.Issue(_admin, new EditMap("duel")));
        Assert.Null(_world.Issue(_admin, new EditMode("deadlock")));
        Assert.IsType<DeadlockObjectiveRulesSnapshot>(_session.Get<ModeRulesSetting>().Value.Objective);
        Assert.NotNull(_world.Issue(_admin, new EditMap("arena")));
        Assert.Equal("duel", _session.Get<MapChoice>().Id);

        Assert.Null(_world.Issue(_admin, new EditMode("deathmatch")));
        Assert.Null(_world.Issue(_admin, new EditMap("arena")));
        Assert.Equal("arena", _session.Get<MapChoice>().Id);
    }

    [Fact]
    public void ARulesEditAppliesAndAnnouncesTheChange()
    {
        MatchConfig next = new() { Rules = new ModeRules { EndCondition = new ScoreTargetRules { Target = 42 } } };

        Assert.Null(_world.Issue(_admin, new EditRules([.. next.ToBytes()])));

        ScoreTargetRulesSnapshot target =
            Assert.IsType<ScoreTargetRulesSnapshot>(_session.Get<ModeRulesSetting>().Value.EndCondition);
        Assert.Equal(42, target.Target);
        (Entity happening, SettingsChanged changed) = Assert.Single(_world.ListHappenings<SettingsChanged>());
        Assert.NotEmpty(changed.Deltas);
        Assert.Equal(_admin, happening.FindTarget<Actor>());
    }

    [Fact]
    public void UnreadableOrInvalidRulesChangeNothing()
    {
        MatchConfigSnapshot before = TestWorld.ReadConfig(_session);
        MatchConfig endless = new() { Rules = new ModeRules { EndCondition = new NoEndConditionRules() } };

        Assert.NotNull(_world.Issue(_admin, new EditRules([1, 2, 3])));
        Assert.NotNull(_world.Issue(_admin, new EditRules([.. endless.ToBytes()])));

        Assert.Equal(before, TestWorld.ReadConfig(_session));
        Assert.Empty(_world.ListHappenings<SettingsChanged>());
    }

    [Fact]
    public void AModeEditAppliesItsRulesAndNamesTheMode()
    {
        Assert.Null(_world.Issue(_admin, new EditMode("teamdeathmatch")));

        Assert.True(_session.Get<ModeRulesSetting>().Value.Teams);
        (Entity _, SettingsChanged changed) = Assert.Single(_world.ListHappenings<SettingsChanged>());
        LobbySettingDelta delta = Assert.Single(changed.Deltas);
        Assert.Equal(("Deathmatch", "Team Deathmatch"), (delta.Before, delta.After));
    }

    [Fact]
    public void AMapEditSelectsAndLoadsTheMap()
    {
        _world.AddMap(TestWorld.CreateMap("duel", "Duel", ObjectiveTests.Zones()));

        Assert.Null(_world.Issue(_admin, new EditMap("duel")));

        Assert.Equal(new MapChoice("duel", "Duel", "duel-hash"), _session.Get<MapChoice>());
        Assert.NotEmpty(_world.World.Zones.All);
        (Entity _, SettingsChanged changed) = Assert.Single(_world.ListHappenings<SettingsChanged>());
        LobbySettingDelta delta = Assert.Single(changed.Deltas);
        Assert.Equal(("Arena", "Duel"), (delta.Before, delta.After));
    }

    [Fact]
    public void UnknownOrUnloadableChoicesChangeNothing()
    {
        _world.Maps.Add(TestWorld.CreateMap("elsewhere", "Elsewhere"));
        _world.World.Spawn().Set(new MapOption("broken", "Broken"));
        MatchConfigSnapshot before = TestWorld.ReadConfig(_session);

        Assert.NotNull(_world.Issue(_admin, new EditMode("brawl")));
        Assert.NotNull(_world.Issue(_admin, new EditMap("elsewhere")));
        Assert.NotNull(_world.Issue(_admin, new EditMap("broken")));

        Assert.Equal(before, TestWorld.ReadConfig(_session));
        Assert.Equal("arena", _session.Get<MapChoice>().Id);
    }

    [Fact]
    public void OnlyAnAdminEditsAndOnlyInTheLobby()
    {
        Entity guest = _world.Connect("guest");
        _world.Step();
        MatchConfigSnapshot before = TestWorld.ReadConfig(_session);

        Assert.NotNull(_world.Issue(guest, new EditMode("teamdeathmatch")));
        Assert.Equal(before, TestWorld.ReadConfig(_session));

        _world.Issue(_admin, new SetReady(true));
        _world.Issue(guest, new SetReady(true));
        _world.Step();
        Assert.NotNull(_world.FindMatch());
        Assert.NotNull(_world.Issue(_admin, new EditMode("teamdeathmatch")));
        Assert.Equal(before, TestWorld.ReadConfig(_session));
    }
}
