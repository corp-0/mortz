using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Session;
using Mortz.Client.Ui;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Extensions;

namespace Mortz.Client.Match;

/// <summary>Picks which score HUD is alive from the match rules.</summary>
[Meta(typeof(IAutoNode))]
public partial class ScoreHudHost : ViewVariantHost<ScoreHudKind>
{
    [Export] private PackedScene _playerKills = null!;
    [Export] private PackedScene _teamKills = null!;

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    public override void _Notification(int what) => this.Notify(what);

    public void OnResolved()
    {
        this.Subscribe(() => Session.WorldChanged += OnWorldChanged, () => Session.WorldChanged -= OnWorldChanged);
        RefreshScores();
    }

    protected override ScoreHudKind CurrentKey() =>
        ReadRules()?.Teams == true ? ScoreHudKind.TEAM_KILLS : ScoreHudKind.PLAYER_KILLS;

    protected override PackedScene SceneFor(ScoreHudKind key) =>
        key == ScoreHudKind.TEAM_KILLS ? _teamKills : _playerKills;

    private void OnWorldChanged(Dirty changed)
    {
        if (HasRulesChanged(changed))
            RefreshScores();
    }

    private static bool HasRulesChanged(Dirty changed)
    {
        if (changed.HasChanged<MatchPhase>())
            return true;
        return changed.HasChanged<ModeRulesSetting>();
    }

    private void RefreshScores()
    {
        // Without an end condition only the objective decides, so kills don't matter.
        Visible = ReadRules() is { } rules && rules.EndCondition is not NoEndConditionRulesSnapshot;
        if (Visible)
            Refresh();
    }

    private ModeRulesSnapshot? ReadRules() =>
        Session.World.FindSingle<MatchPhase>()?.Entity.Find<ModeRulesSetting>()?.Value;
}
