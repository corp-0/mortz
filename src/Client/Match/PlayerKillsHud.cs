using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Session;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Extensions;

namespace Mortz.Client.Match;

/// <summary>Free-for-all score HUD: the local player's kills and deaths.</summary>
[Meta(typeof(IAutoNode))]
public partial class PlayerKillsHud : Control
{
    [Export] private Label _scoreLabel = null!;

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    public override void _Notification(int what) => this.Notify(what);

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
        if (changed.HasChanged<DeathCount>())
            return true;
        return changed.HasChanged<Owner>();
    }

    // A just-swapped-out view can still get the swap's own event: skip it.
    private void Render()
    {
        if (!IsInsideTree())
            return;
        int kills = 0;
        int deaths = 0;
        if (Session.Player?.Body is { } body)
        {
            kills = body.Find<Kills>()?.Value ?? 0;
            deaths = body.Find<DeathCount>()?.Value ?? 0;
        }

        _scoreLabel.Text = $"K {kills} / D {deaths}";
    }
}
