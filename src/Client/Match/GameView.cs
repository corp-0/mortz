using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Content;
using Mortz.Client.Match.PlayerHud;
using Mortz.Client.Net;
using Mortz.Client.Players;
using Mortz.Client.Replay;
using Mortz.Client.Replication;
using Mortz.Client.Spectating;
using Mortz.Client.Ui;
using Mortz.Client.Views;
using Mortz.Core.Features;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Objectives;
using Mortz.Core.Match.Participation;
using Mortz.Core.Replication;
using Mortz.Core.Sim;
using Mortz.Extensions;
#if TOOLS
using Mortz.Client.E2E;
#endif

namespace Mortz.Client.Match;

/// <summary>Composition root of the in-game screen, wired in GameView.tscn.</summary>
[Meta(typeof(IAutoNode))]
public partial class GameView : Node2D, IProvide<FeatureScope>, IProvide<GameMap>
{
    [Export] private PackedScene _gameMapScene = null!;
    [Export] private RopeOverlay _ropes = null!;
    [Export] private LocalPlayerController _localPlayer = null!;
    [Export] private PlayerViewManager _players = null!;
    [Export] private MortarClient _mortarClient = null!;
    [Export] private PlayerStatusHud _hud = null!;
    [Export] private ObjectiveHud[] _objectiveHuds = [];
    [Export] private FinalKillReplay _finalKillReplay = null!;
    [Export] private SpectatorController _spectator = null!;

    [Dependency] private INetwork Network => this.DependOn<INetwork>();

    private ClientPlayers Players => _match.Feature<ClientPlayers>();

    FeatureScope IProvide<FeatureScope>.Value() => _match;
    GameMap IProvide<GameMap>.Value() => _gameMap;

    public override void _Notification(int what) => this.Notify(what);

    /// <summary>Diagnostics tap: a snapshot was buffered and reconciled.</summary>
    public event Action<Snapshot>? SnapshotApplied;

    private FeatureScope _match = null!;
    private ClientMatchRuntime _runtime = null!;
    private SnapshotInterpolator Interpolator => _runtime.Interpolator;
    private GameMap _gameMap = null!;
    private ClientMatchState _matchState = null!;
    private LiveMatchFrameBuilder _frameBuilder = null!;
    private MatchSceneRenderer _renderer = null!;

    public string MapId { get; private set; } = "";

    public int NewestSnapshotTick => Interpolator.NewestTick;
    public float RenderTick => Interpolator.RenderTick;

    /// <summary>Must be called right after instantiating, before entering the tree:
    /// it mounts the map the other nodes depend on.</summary>
    public void Initialize(FeatureScope match, MapPackage map)
    {
        _match = match;
        ClientMatchRuntime runtime = match.Feature<ClientMatchRuntime>();
        _runtime = runtime;
        ClientMatchState matchState = match.Feature<ClientMatchState>();
        _matchState = matchState;
        MapId = map.MapId;
        _gameMap = _gameMapScene.Instantiate<GameMap>();
        _gameMap.Initialize(map, runtime.Terrain);
        _gameMap.SetZonesVisible(PlayerView.DrawSimBoxes);
        AddChild(_gameMap);
        // Terrain draws under players, mortars and ropes. AddChild would leave it on top.
        MoveChild(_gameMap, 0);
        _localPlayer.Initialize(runtime);
        _spectator.Initialize(new Vector2(map.Width / 2f, map.Height / 2f));
        _frameBuilder = new LiveMatchFrameBuilder();
        _renderer = new MatchSceneRenderer(_players, _mortarClient.ViewManager, _ropes);
        _finalKillReplay.Initialize(_renderer);
        _hud.Configure(PlayerStats.Resolve(runtime.Config.ToMutable()));
        _hud.Visible = matchState.Participation.Activity == MatchActivity.ACTIVE;
        PresentObjective(matchState.Objective);
    }

    public void OnResolved()
    {
        this.Subscribe(() => _runtime.SnapshotApplied += OnSnapshotApplied,
            () => _runtime.SnapshotApplied -= OnSnapshotApplied);
        this.Subscribe(() => Players.MatchStatsChanged += OnMatchStatsChanged,
            () => Players.MatchStatsChanged -= OnMatchStatsChanged);
        this.Subscribe(() => _matchState.ParticipationChanged += OnParticipationChanged,
            () => _matchState.ParticipationChanged -= OnParticipationChanged);
        this.Provide();
        ClientPlayer? local = Players.Find(Network.LocalPeerId);
        if (local != null)
            OnMatchStatsChanged(local);
#if TOOLS
        // Built in code, never declared in GameView.tscn: see ClientE2ERoot.
        ClientE2ERoot.AttachMatch(this, _localPlayer);
#endif
    }

    public void OnReady()
    {
        Input.MouseMode = Input.MouseModeEnum.Confined;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed("toggle_sim_boxes"))
            return;
        PlayerView.DrawSimBoxes = !PlayerView.DrawSimBoxes;
        _gameMap.SetZonesVisible(PlayerView.DrawSimBoxes);
    }

    public void OnExitTree() => Input.MouseMode = Input.MouseModeEnum.Visible;

    private void OnParticipationChanged(MatchParticipation participation)
    {
        _hud.Visible = participation.Activity == MatchActivity.ACTIVE;
    }

    private void OnSnapshotApplied(Snapshot snapshot) => SnapshotApplied?.Invoke(snapshot);

    private void PresentObjective(ObjectiveState objective)
    {
        foreach (ObjectiveHud hud in _objectiveHuds)
        {
            hud.Present(objective);
        }
    }

    private void OnMatchStatsChanged(ClientPlayer player)
    {
        if (player.PeerId != Network.LocalPeerId || player.Match == null)
            return;
        _hud.Configure(player.Match.Stats);
    }

    public override void _Process(double delta)
    {
        if (_finalKillReplay.ConsumeFrame((float)delta))
            return;

        InterpolatedState? state = Interpolator.Advance((float)delta);
        if (state == null)
            return;

        int localId = Network.LocalPeerId;
        PlayerState? localState = _localPlayer.Initialized ? _localPlayer.State : null;
        PresentedMatchFrame frame = _frameBuilder.Build(
            RenderTick,
            state,
            localId,
            localState,
            _localPlayer.CorrectionOffset,
            _localPlayer.Aim,
            _mortarClient.SampleRemoteMortars(),
            _localPlayer.Shells,
            _localPlayer.CompletedShells) with
        { Objective = _matchState.Objective };
        _renderer.Apply(frame, MatchRenderMode.LIVE);
        PresentObjective(frame.Objective);
        _finalKillReplay.Record(frame);

        Vector2? localCameraPosition = null;
        if (localState is PlayerState local)
        {
            _hud.UpdateFrom(local);
            localCameraPosition = new Vector2(
                                      local.Position.X,
                                      local.Position.Y - SimConfig.PLAYER_HALF_HEIGHT) +
                                  _localPlayer.CorrectionOffset;
        }

        _spectator.Present(state.Players, localCameraPosition, NewestSnapshotTick);
    }
}
