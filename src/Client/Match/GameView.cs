using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Announcements;
using Mortz.Client.Content;
using Mortz.Client.Match.PlayerHud;
using Mortz.Client.Presentation;
using Mortz.Client.Replay;
using Mortz.Client.Session;
using Mortz.Client.Spectating;
using Mortz.Client.Ui;
using Mortz.Client.Views;
using Mortz.Core.Match.Objectives;
using Mortz.Core.Match.Participation;
using Mortz.Core.Sim;
using Mortz.Extensions;
#if TOOLS
using Mortz.Client.E2E;
#endif

namespace Mortz.Client.Match;

[Meta(typeof(IAutoNode))]
public partial class GameView : Node2D, IProvide<GameMap>, IProvide<IAnnouncementDirector>
{
    public const float INTERPOLATION_TICKS = 4;

    private const float RENDER_SNAP_TICKS = 8;
    private const float RENDER_CATCH_UP_PER_SECOND = 3;
    private const float CORRECTION_HALF_LIFE_SECONDS = 0.08f;

    [Export] private PackedScene _gameMapScene = null!;
    [Export] private RopeOverlay _ropes = null!;
    [Export] private LocalPlayerController _localPlayer = null!;
    [Export] private PlayerViewManager _players = null!;
    [Export] private MortarClient _mortarClient = null!;
    [Export] private PlayerStatusHud _hud = null!;
    [Export] private ObjectiveHud[] _objectiveHuds = [];
    [Export] private FinalKillReplay _finalKillReplay = null!;
    [Export] private SpectatorController _spectator = null!;

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    GameMap IProvide<GameMap>.Value() => _gameMap;

    IAnnouncementDirector IProvide<IAnnouncementDirector>.Value() => _announcements;

    private WorldAnnouncementDirector _announcements = null!;

    public override void _Notification(int what) => this.Notify(what);

    private GameMap _gameMap = null!;
    private MatchSceneRenderer _renderer = null!;
    private bool _simBoxesVisible;
    private float _renderTick = -1;
    private Vec2 _correction;

    public string MapId { get; private set; } = "";

    public float RenderTick => _renderTick;

    public PresentedMatchFrame? LastFrame { get; private set; }

    /// <summary>Must be called right after instantiating, before entering the tree:
    /// it mounts the map the other nodes depend on.</summary>
    public void Initialize(ConnectedSession connected, MapPackage map)
    {
        MapId = map.MapId;
        _gameMap = _gameMapScene.Instantiate<GameMap>();
        _gameMap.Initialize(map);
        _gameMap.SetZonesVisible(_simBoxesVisible);
        AddChild(_gameMap);
        // Terrain draws under players, mortars and ropes. AddChild would leave it on top.
        MoveChild(_gameMap, 0);
        _localPlayer.Initialize(connected);
        _spectator.Initialize(new Vector2(map.Width / 2f, map.Height / 2f));
        _renderer = new MatchSceneRenderer(_players, _mortarClient.ViewManager, _ropes);
        _finalKillReplay.Initialize(_renderer);
        _hud.Visible = false;
    }

    public void OnResolved()
    {
        this.Subscribe(() => Session.Corrected += OnCorrected, () => Session.Corrected -= OnCorrected);
        _announcements = new WorldAnnouncementDirector(Session);
        this.Provide();
#if TOOLS
        // Built in code, never declared in GameView.tscn: see ClientE2ERoot.
        ClientE2ERoot.AttachMatch(this, _localPlayer);
#endif
    }

    public void OnReady() => Input.MouseMode = Input.MouseModeEnum.Confined;

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed("toggle_sim_boxes"))
            return;
        _simBoxesVisible = !_simBoxesVisible;
        _players.SetSimBoxesVisible(_simBoxesVisible);
        _gameMap.SetZonesVisible(_simBoxesVisible);
    }

    public void OnExitTree()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _announcements?.Dispose();
    }

    private void OnCorrected(Vec2 correction) => _correction += correction;

    private void PresentObjective(ObjectiveState objective)
    {
        foreach (ObjectiveHud hud in _objectiveHuds)
        {
            hud.Present(objective);
        }
    }

    public override void _Process(double delta)
    {
        if (_finalKillReplay.ConsumeFrame((float)delta))
            return;
        AdvanceRenderTick((float)delta);
        _correction *= MathF.Pow(0.5f, (float)delta / CORRECTION_HALF_LIFE_SECONDS);

        ObjectiveState objective = DeadlockReadout.Read(Session.World) ?? (ObjectiveState)NoObjectiveState.Instance;
        PresentedMatchFrame frame = LiveMatchFrameBuilder.Build(Session, _renderTick, _correction, _localPlayer.Aim)
            with
        { Objective = objective };
        LastFrame = frame;
        _renderer.Apply(frame, MatchRenderMode.LIVE);
        PresentObjective(frame.Objective);
        _finalKillReplay.Record(frame);

        Vector2? localCameraPosition = null;
        RenderBody? local = FindLocal(frame);
        MatchParticipation participation = Participation.Read(Session.Player);
        _hud.Visible = local is not null && participation.Activity == MatchActivity.ACTIVE;
        if (local is { } body)
        {
            _hud.UpdateFrom(body);
            localCameraPosition = body.BodyCenter.ToVector2();
        }

        _spectator.Present(frame.Players, localCameraPosition, Session.History.NewestTick);
    }

    private void AdvanceRenderTick(float delta)
    {
        int newest = Session.History.NewestTick;
        float target = newest - INTERPOLATION_TICKS;
        if (_renderTick < 0 || MathF.Abs(target - _renderTick) > RENDER_SNAP_TICKS)
        {
            _renderTick = target;
        }
        else
        {
            float equilibrium = target + SimConfig.TICK_RATE / RENDER_CATCH_UP_PER_SECOND;
            float decay = MathF.Exp(-RENDER_CATCH_UP_PER_SECOND * delta);
            _renderTick = equilibrium + (_renderTick - equilibrium) * decay;
        }

        _renderTick = MathF.Min(_renderTick, newest);
    }

    private RenderBody? FindLocal(PresentedMatchFrame frame)
    {
        if (Session.Player is not { } player)
            return null;
        foreach (RenderBody body in frame.Players)
        {
            if (body.Player == player.Id)
                return body;
        }

        return null;
    }
}
