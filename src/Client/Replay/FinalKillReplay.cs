using System.Collections.Immutable;
using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Effects;
using Mortz.Client.Match;
using Mortz.Client.Presentation;
using Mortz.Client.Session;
using Mortz.Client.Spectating;
using Mortz.Client.Views;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Extensions;

namespace Mortz.Client.Replay;

/// <summary>Owns the final-kill cinematic: event handling, render history,
/// freeze state, playback, camera, temporary terrain, effects, and hold.</summary>
[Meta(typeof(IAutoNode))]
public partial class FinalKillReplay : Node
{
    private const float IMPACT_HOLD_SECONDS = 0.12f;
    private const float REPLAY_ZOOM = 1.65f;

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    [Dependency] private GameMap Map => this.DependOn<GameMap>();

    [Export] private EffectsSpawner _effects = null!;
    [Export] private RopeOverlay _ropes = null!;
    [Export] private LocalPlayerController _localPlayer = null!;
    [Export] private PlayerViewManager _players = null!;
    [Export] private MortarViewManager _mortars = null!;
    [Export] private Camera2D _replayCamera = null!;
    [Export] private SpectatorController _spectator = null!;

    private readonly ReplayHistory _history = new();
    private FinalKill? _pendingFinalKill;
    private FinalKill _finalKill = null!;
    private ReplayClip? _clip;
    private float _cursor;
    private float _impactHold;
    private bool _impactPlayed;
    private bool _replaying;
    private bool _matchFrozen;
    private MatchSceneRenderer? _renderer;
    private Vector2 _cameraStart;
    private Vector2 _cameraStartZoom;
    private Vector2 _cameraStartOffset;
    private float _cameraStartRotation;

    public bool MatchFrozen => _matchFrozen;

    public override void _Notification(int what) => this.Notify(what);

    public void Initialize(MatchSceneRenderer renderer)
    {
        if (!renderer.Uses(_players, _mortars, _ropes))
            throw new InvalidOperationException("Replay must use the live match renderer.");
        _renderer = renderer;
    }

    public void OnResolved()
    {
        this.Subscribe(() => Session.WorldChanged += OnWorldChanged, () => Session.WorldChanged -= OnWorldChanged);
    }

    public override void _ExitTree()
    {
        ClientClock.Reset();
        _replayCamera.Enabled = false;
    }

    public void Record(PresentedMatchFrame frame) => _history.Add(frame);

    /// <summary>Advances replay work. True means live rendering stays frozen.</summary>
    public bool ConsumeFrame(float delta)
    {
        if (_pendingFinalKill is { } finalKill)
        {
            Begin(finalKill);
            _pendingFinalKill = null;
        }

        if (_replaying)
            Advance(delta);
        return _matchFrozen;
    }

    private void OnWorldChanged(Dirty changed)
    {
        if (_matchFrozen || FinalKill.Read(Session.World, Session.World.Tick) is not { } final)
            return;
        OnFinalKill(final);
    }

    private void OnFinalKill(FinalKill msg)
    {
        if (_matchFrozen)
            return;
        _matchFrozen = true;
        _spectator.SetReplayActive(true);
        _pendingFinalKill = msg;
    }

    private void Begin(FinalKill finalKill)
    {
        ReplayClip? clip = _history.Capture(finalKill.Tick);
        if (clip == null)
        {
            _effects.PlayWithoutReplay(finalKill);
            return;
        }

        _finalKill = finalKill;
        _clip = clip;
        _cursor = clip.StartTick;
        _impactHold = 0;
        _impactPlayed = false;
        _replaying = true;
        ClientClock.BeginReplay();
        _effects.BeginReplay(finalKill);
        Map.BeginReplayTerrain(finalKill);

        PresentedMatchFrame first = clip.Sample(clip.StartTick);
        CloneGameplayCamera(first, finalKill);
        _replayCamera.Enabled = true;
        Render(first, hideVictim: false);
    }

    private void Advance(float delta)
    {
        ReplayClip clip = _clip!;
        if (_impactHold > 0)
        {
            _impactHold -= delta;
            if (_impactHold <= 0)
                FinishPlayback();
            return;
        }

        _cursor = Math.Min(
            clip.EndTick,
            _cursor + delta * SimConfig.TICK_RATE * ClientClock.TimeScale);
        float progress = (clip.EndTick - clip.StartTick) > 0
            ? (_cursor - clip.StartTick) / (clip.EndTick - clip.StartTick)
            : 1f;
        bool atImpact = _cursor >= clip.EndTick;
        Render(clip.Sample(_cursor), hideVictim: atImpact);
        UpdateCamera(progress);
        if (!atImpact || _impactPlayed)
            return;
        _impactPlayed = true;
        Map.ShowReplayImpact();
        _effects.PlayReplayImpact(_finalKill);
        _impactHold = IMPACT_HOLD_SECONDS;
    }

    private void Render(PresentedMatchFrame frame, bool hideVictim)
    {
        if (hideVictim)
        {
            frame = frame with
            {
                Players = frame.Players.Select(player =>
                    player.Player == _finalKill.Victim ? player with { IsAlive = false } : player)
                    .ToImmutableArray(),
            };
        }

        (_renderer ?? throw new InvalidOperationException("Replay renderer was not initialized."))
            .Apply(frame, MatchRenderMode.REPLAY);
    }

    private void UpdateCamera(float progress)
    {
        float eased = progress * progress * (3f - 2f * progress);
        Vector2 focus = (_finalKill.ImpactAt ?? _finalKill.DeathAt).ToVector2();
        _replayCamera.GlobalPosition = _cameraStart.Lerp(focus, eased);
        _replayCamera.Zoom = _cameraStartZoom.Lerp(_cameraStartZoom * REPLAY_ZOOM, eased);
        _replayCamera.Offset = _cameraStartOffset.Lerp(Vector2.Zero, eased);
        _replayCamera.GlobalRotation = Mathf.LerpAngle(_cameraStartRotation, 0, eased);
    }

    private void CloneGameplayCamera(PresentedMatchFrame first, FinalKill finalKill)
    {
        Camera2D? gameplayCamera = GetViewport().GetCamera2D();
        if (gameplayCamera != null && gameplayCamera != _replayCamera)
        {
            _replayCamera.GlobalTransform = gameplayCamera.GlobalTransform;
            _replayCamera.Zoom = gameplayCamera.Zoom;
            _replayCamera.Offset = gameplayCamera.Offset;
            _replayCamera.IgnoreRotation = gameplayCamera.IgnoreRotation;
            _replayCamera.AnchorMode = gameplayCamera.AnchorMode;
        }
        else
        {
            EntityId? localId = Session.Player?.Id;
            int localIndex = -1;
            for (int i = 0; i < first.Players.Length; i++)
            {
                if (first.Players[i].Player != localId)
                    continue;
                localIndex = i;
                break;
            }

            _replayCamera.GlobalPosition = localIndex >= 0
                ? first.Players[localIndex].BodyCenter.ToVector2()
                : (finalKill.ImpactAt ?? finalKill.DeathAt).ToVector2();
            _replayCamera.GlobalRotation = 0;
            _replayCamera.Zoom = Vector2.One;
            _replayCamera.Offset = Vector2.Zero;
        }

        _cameraStart = _replayCamera.GlobalPosition;
        _cameraStartZoom = _replayCamera.Zoom;
        _cameraStartOffset = _replayCamera.Offset;
        _cameraStartRotation = _replayCamera.GlobalRotation;
    }

    private void FinishPlayback()
    {
        _replaying = false;
        _renderer!.EndReplay();
        _effects.EndReplay();
        Map.EndReplayTerrain();
        _clip = null;
    }
}
