using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Replication;
using Mortz.Core.Features;
using Mortz.Core.Match.Participation;
using Mortz.Core.Sim;
using Mortz.Extensions;

namespace Mortz.Client.Match;

/// <summary>Samples local input and exposes prediction for presentation and diagnostics.</summary>
[Meta(typeof(IAutoNode))]
public partial class LocalPlayerController : Node2D
{
    /// <summary>Diagnostics tap: an input packet went out; the newest seq it carries.</summary>
    public event Action<int>? PacketSent;
    /// <summary>Diagnostics tap: reconciled against a snapshot (ack, correction).</summary>
    public event Action<int, Vec2>? Reconciled;

    /// <summary>Debug/E2E hook: rewrites the sampled buttons before they enter prediction.</summary>
    public Func<int, InputButtons, InputButtons>? ButtonFilter { get; set; }
    /// <summary>Debug/E2E hook: recomputes the aim each tick (e.g. seek an enemy).</summary>
    public Func<byte>? AimProvider { get; set; }

    private ClientMatchRuntime _runtime = null!;
    private Predictor Predictor => _runtime.Predictor;
    private byte _aim;
    private MatchParticipation _participation = MatchParticipation.Active;

    [Dependency] private FeatureScope Scope => this.DependOn<FeatureScope>();
    private ClientMatchState MatchState => Scope.Feature<ClientMatchState>();

    /// <summary>False until the first snapshot containing the local player arrives.</summary>
    public bool Initialized => Predictor.Initialized;
    public PlayerState State => Predictor.State;
    public int NextSeq => Predictor.NextSeq;
    public byte Aim => _aim;
    public IReadOnlyList<(int SpawnSeq, MortarState Shell)> Shells => Predictor.Shells;
    public bool Frozen => !_runtime.CanAdvance;

    /// <summary>Must be called right after instantiating, before entering the tree.</summary>
    public void Initialize(ClientMatchRuntime runtime)
    {
        _runtime = runtime;
        runtime.SampleInput = Sample;
    }

    private void OnPacketSent(int sequence) => PacketSent?.Invoke(sequence);
    private void OnReconciled(int ack, Vec2 correction) => Reconciled?.Invoke(ack, correction);

    public override void _Notification(int what) => this.Notify(what);

    public void OnResolved()
    {
        _participation = MatchState.Participation;
        this.Subscribe(() => MatchState.ParticipationChanged += OnParticipationChanged,
            () => MatchState.ParticipationChanged -= OnParticipationChanged);
        this.Subscribe(() => _runtime.PacketSent += OnPacketSent, () => _runtime.PacketSent -= OnPacketSent);
        this.Subscribe(() => _runtime.Reconciled += OnReconciled, () => _runtime.Reconciled -= OnReconciled);
    }

    public void OnExitTree() => _runtime.SampleInput = null;

    private PlayerInput Sample()
    {
        if (Frozen || _participation.Seat == MatchSeat.SPECTATOR)
            return default;

        InputButtons buttons = _participation.Activity == MatchActivity.ACTIVE
            ? InputSampler.Sample()
            : InputButtons.NONE;

        if (Predictor.Initialized && _participation.Activity == MatchActivity.ACTIVE)
        {
            Vector2 toMouse = GetGlobalMousePosition() - State.BodyCenter.ToVector2();
            if (toMouse.LengthSquared() > 1)
                _aim = PlayerInput.AimFromVector(new Vec2(toMouse.X, toMouse.Y));
        }

        if (ButtonFilter != null)
            buttons = ButtonFilter(Predictor.NextSeq, buttons);
        if (AimProvider != null)
            _aim = AimProvider();

        return new PlayerInput(buttons, _aim);
    }

    public IReadOnlySet<int> CompletedShells => Predictor.CompletedShells;

    private void OnParticipationChanged(MatchParticipation participation) =>
        _participation = participation;
}
