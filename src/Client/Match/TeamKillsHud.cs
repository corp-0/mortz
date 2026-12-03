using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Session;
using Mortz.Client.Ui;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Teams;
using Mortz.Extensions;

namespace Mortz.Client.Match;

/// <summary>Team score HUD: team vs team kill totals in the team colors.</summary>
[Meta(typeof(IAutoNode))]
public partial class TeamKillsHud : Control
{
    [Export] private Label _team1Label = null!;
    [Export] private Label _team2Label = null!;

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    public override void _Notification(int what) => this.Notify(what);

    public void OnReady()
    {
        _team1Label.AddThemeColorOverride("font_color", TeamColors.Blue);
        _team2Label.AddThemeColorOverride("font_color", TeamColors.Red);
    }

    public void OnResolved()
    {
        this.Subscribe(() => Session.WorldChanged += OnWorldChanged, () => Session.WorldChanged -= OnWorldChanged);
        Render();
    }

    private void OnWorldChanged(Dirty changed)
    {
        if (HasScoreChanged(changed))
            Render();
    }

    private static bool HasScoreChanged(Dirty changed)
    {
        if (changed.HasChanged<Kills>())
            return true;
        return changed.HasChanged<TeamSide>();
    }

    // A just-swapped-out view can still get the swap's own event: skip it.
    private void Render()
    {
        if (!IsInsideTree())
            return;
        _team1Label.Text = CountKills(Team.BLUE).ToString();
        _team2Label.Text = CountKills(Team.RED).ToString();
    }

    private int CountKills(Team team)
    {
        foreach ((Entity side, TeamSide value) in Session.World.Query<TeamSide>())
        {
            if (value.Value == team)
                return side.Find<Kills>()?.Value ?? 0;
        }

        return 0;
    }
}
