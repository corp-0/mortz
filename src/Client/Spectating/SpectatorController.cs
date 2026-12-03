using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Chat;
using Mortz.Client.Presentation;
using Mortz.Client.Session;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Participation;
using Mortz.Core.Sim;
using Mortz.Extensions;

namespace Mortz.Client.Spectating;

[Meta(typeof(IAutoNode))]
public partial class SpectatorController : Node
{
    [Export] private Camera2D _camera = null!;
    [Export] private SpectatorHud _hud = null!;

    [Dependency]
    private ClientSession Session => this.DependOn<ClientSession>();

    private readonly List<EntityId> _targets = [];
    private MatchParticipation _participation = MatchParticipation.Active;
    private Vector2 _fallback;
    private EntityId? _targetPeerId;
    private bool _replayActive;
    private bool _matchEnded;

    public override void _Notification(int what) => this.Notify(what);

    public void Initialize(Vector2 fallback)
    {
        _fallback = fallback;
        _camera.GlobalPosition = fallback;
    }

    public void OnResolved() => ApplyPresentation();

    private void Follow(MatchParticipation next)
    {
        if (next == _participation)
            return;
        _participation = next;
        if (next.Activity != MatchActivity.SPECTATING)
            _targetPeerId = null;
        ApplyPresentation();
    }

    public void Present(IReadOnlyList<RenderBody> players, Vector2? localPosition,
        int newestTick)
    {
        Follow(Participation.Read(Session.Player));
        if (!_matchEnded && Session.World.FindSingle<MatchPhase>()?.Entity.FindTarget<Winner>() is not null)
        {
            _matchEnded = true;
            _hud.HideStatus();
        }

        if (_matchEnded)
            return;
        _targets.Clear();
        foreach (RenderBody player in players)
        {
            if (player.Player != Session.Player?.Id && player.IsAlive)
                _targets.Add(player.Player);
        }
        _targets.Sort();

        float? seconds = SecondsUntilReturn(newestTick);
        switch (_participation.Activity)
        {
            case MatchActivity.ACTIVE:
                if (localPosition is Vector2 activePosition)
                    _camera.GlobalPosition = activePosition;
                _hud.HideStatus();
                break;
            case MatchActivity.DEATH_PRESENTATION:
                if (localPosition is Vector2 deathPosition)
                    _camera.GlobalPosition = deathPosition;
                _hud.ShowDeathPresentation(seconds);
                break;
            case MatchActivity.SPECTATING:
                PresentSpectator(players, seconds);
                break;
        }
    }

    public void SetReplayActive(bool active)
    {
        _replayActive = active;
        _camera.Enabled = !active;
        if (active)
            _hud.HideStatus();
        else
            ApplyPresentation();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_replayActive || _matchEnded ||
            _participation.Activity != MatchActivity.SPECTATING || ChatInputGuard.IsTyping)
        {
            return;
        }
        if (@event.IsActionPressed("move_left"))
            Cycle(-1);
        else if (@event.IsActionPressed("move_right"))
            Cycle(1);
    }

    private void PresentSpectator(IReadOnlyList<RenderBody> players, float? seconds)
    {
        if (_targetPeerId is not { } target || !_targets.Contains(target))
            _targetPeerId = _targets.Count > 0 ? _targets[0] : null;
        if (_targetPeerId is not { } selected)
        {
            _camera.GlobalPosition = _fallback;
            _hud.ShowSpectating("", seconds, canCycle: false);
            return;
        }
        foreach (RenderBody player in players)
        {
            if (player.Player != selected)
                continue;
            _camera.GlobalPosition = player.BodyCenter.ToVector2();
            break;
        }
        string name = Session.World[selected].Find<PlayerName>()?.Value ?? "";
        _hud.ShowSpectating(name, seconds, _targets.Count > 1);
    }

    private void Cycle(int direction)
    {
        if (_targets.Count < 2)
            return;
        int current = _targetPeerId is { } peerId ? _targets.IndexOf(peerId) : -1;
        int next = (current + direction + _targets.Count) % _targets.Count;
        _targetPeerId = _targets[next];
    }

    private float? SecondsUntilReturn(int newestTick)
    {
        if (_participation.ReturnTick < 0 || newestTick < 0)
            return null;
        return Math.Max(0, _participation.ReturnTick - newestTick) / (float)SimConfig.TICK_RATE;
    }

    private void ApplyPresentation()
    {
        _camera.Enabled = !_replayActive;
        if (_replayActive || _participation.Activity == MatchActivity.ACTIVE)
            _hud.HideStatus();
    }
}
