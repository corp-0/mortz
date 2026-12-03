using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Audio;
using Mortz.Client.Chat;
using Mortz.Client.Presentation;
using Mortz.Client.Session;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Teams;
using Mortz.Extensions;

namespace Mortz.Client.Views;

/// placements between BeginFrame and Prune, anyone not placed despawns.</summary>
[Meta(typeof(IAutoNode))]
public partial class PlayerViewManager : Node2D
{
    [Export] private PackedScene _playerScene = null!;

    [Dependency] private ISfx Sfx => this.DependOn<ISfx>();

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    /// <summary>A remote player's rendered feet position this frame (lag probe tap).</summary>
    public event Action<Vector2>? RemotePlaced;

    private readonly Dictionary<EntityId, PlayerView> _views = [];
    private readonly HashSet<EntityId> _placed = [];
    private bool _simBoxesVisible;

    public override void _Notification(int what) => this.Notify(what);

    public void SetSimBoxesVisible(bool visible)
    {
        _simBoxesVisible = visible;
        foreach (PlayerView view in _views.Values)
        {
            view.SetSimBoxVisible(visible);
        }
    }

    public void BeginFrame() => _placed.Clear();

    public void Place(in RenderBody body, MatchRenderMode mode = MatchRenderMode.LIVE)
    {
        Entity player = Session.World[body.Player];
        if (!player.Exists)
            return;
        _placed.Add(body.Player);
        bool isLocal = Session.Player == player;
        if (!isLocal)
            RemotePlaced?.Invoke(body.Position.ToVector2());
        if (!_views.TryGetValue(body.Player, out PlayerView? view))
        {
            view = _playerScene.Instantiate<PlayerView>();
            view.Attach(Sfx);
            view.SetIsLocal(isLocal);
            view.SetSimBoxVisible(_simBoxesVisible);
            AddChild(view);
            _views[body.Player] = view;
        }

        Team? team = player.FindTarget<Squad>()?.Find<TeamSide>()?.Value;
        view.ShowIdentity(player.Get<PlayerName>().Value, team, player.Find<Appearance>() ?? default);
        view.Apply(body, playTransitions: mode == MatchRenderMode.LIVE);
        bool isTyping = isLocal ? ChatInputGuard.IsTyping : player.Has<Typing>();
        view.SetTyping(mode == MatchRenderMode.LIVE && isTyping);
    }

    /// <summary>Despawn every view not placed since BeginFrame.</summary>
    public void Prune()
    {
        foreach (EntityId player in _views.Keys.ToArray())
        {
            if (_placed.Contains(player))
                continue;
            _views[player].QueueFree();
            _views.Remove(player);
        }
    }
}
