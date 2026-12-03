using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Session;
using Mortz.Client.Ui;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Extensions;

namespace Mortz.Client.Menus;

/// <summary>Picks which lobby roster layout is alive from the Teams rule.</summary>
[Meta(typeof(IAutoNode))]
public partial class RosterHost : ViewVariantHost<RosterLayout>
{
    [Export] private PackedScene _single = null!;
    [Export] private PackedScene _teamColumns = null!;

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    public override void _Notification(int what) => this.Notify(what);

    public void OnResolved()
    {
        this.Subscribe(() => Session.WorldChanged += OnWorldChanged, () => Session.WorldChanged -= OnWorldChanged);
        Refresh();
    }

    protected override RosterLayout CurrentKey()
    {
        bool hasTeams = Session.World.FindSingle<Core.Components.Session>()?.Entity.Find<ModeRulesSetting>()?.Value.Teams
                        == true;
        return hasTeams ? RosterLayout.TEAM_COLUMNS : RosterLayout.SINGLE;
    }

    protected override PackedScene SceneFor(RosterLayout key) =>
        key == RosterLayout.TEAM_COLUMNS ? _teamColumns : _single;

    private void OnWorldChanged(Dirty changed) => Refresh();
}
