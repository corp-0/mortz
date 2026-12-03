using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Session;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Teams;
using Mortz.Extensions;

namespace Mortz.Client.Match;

/// <summary>Mode-independent winner banner shown during the victory lap.</summary>
[Meta(typeof(IAutoNode))]
public partial class WinnerBanner : Control
{
    [Export] private Label _winnerLabel = null!;

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    public override void _Notification(int what) => this.Notify(what);

    public void OnResolved()
    {
        this.Subscribe(() => Session.WorldChanged += OnWorldChanged, () => Session.WorldChanged -= OnWorldChanged);
        Render();
    }

    private void OnWorldChanged(Dirty changed)
    {
        if (HasWinnerChanged(changed))
            Render();
    }

    private static bool HasWinnerChanged(Dirty changed)
    {
        if (changed.HasChanged<Winner>())
            return true;
        return changed.HasChanged<PlayerName>();
    }

    private void Render()
    {
        if (Session.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return;
        if (match.FindTarget<Winner>() is not { } winner)
            return;
        _winnerLabel.Text = $"{Describe(winner)} wins!";
        _winnerLabel.Visible = true;
    }

    private static string Describe(Entity winner)
    {
        if (winner.TryGet(out TeamSide side))
            return Teams.Name(side.Value);
        return winner.Find<PlayerName>()?.Value ?? "Someone";
    }
}
