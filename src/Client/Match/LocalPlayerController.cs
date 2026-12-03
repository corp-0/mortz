using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Presentation;
using Mortz.Client.Session;
using Mortz.Core.Components;
using Mortz.Core.Match.Participation;
using Mortz.Core.Sim;
using Mortz.Extensions;
using Mortz.Protocol.Net;

namespace Mortz.Client.Match;

[Meta(typeof(IAutoNode))]
public partial class LocalPlayerController : Node2D
{
    /// <summary>Diagnostics tap: an input packet went out; the newest seq it carries.</summary>
    public event Action<int>? PacketSent;

    public event Action<int, Vec2>? Reconciled;

    /// <summary>Debug/E2E hook: rewrites the sampled buttons before they enter prediction.</summary>
    public Func<int, InputButtons, InputButtons>? ButtonFilter { get; set; }

    /// <summary>Debug/E2E hook: recomputes the aim each tick (e.g. seek an enemy).</summary>
    public Func<byte>? AimProvider { get; set; }

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    private ConnectedSession _connected = null!;
    private byte _aim;

    public byte Aim => _aim;

    public int NextSeq => Session.NextSeq;

    public override void _Notification(int what) => this.Notify(what);

    /// <summary>Must be called right after instantiating, before entering the tree.</summary>
    public void Initialize(ConnectedSession connected)
    {
        _connected = connected;
        connected.SampleInput = Sample;
    }

    public void OnResolved() =>
        this.Subscribe(() => Session.Corrected += OnCorrected, () => Session.Corrected -= OnCorrected);

    public void OnExitTree()
    {
        if (_connected.SampleInput == Sample)
            _connected.SampleInput = null;
    }

    private void OnCorrected(Vec2 correction) => Reconciled?.Invoke(Session.World.Tick, correction);

    private PlayerInput Sample()
    {
        int seq = Session.NextSeq;
        if ((seq + 1) % NetConfig.TICKS_PER_INPUT_PACKET == 0)
            PacketSent?.Invoke(seq);
        if (!IsPlaying())
            return default;
        MatchParticipation participation = Participation.Read(Session.Player);
        if (participation.Seat == MatchSeat.SPECTATOR)
            return default;

        bool isActive = participation.Activity == MatchActivity.ACTIVE;
        InputButtons buttons = isActive ? InputSampler.Sample() : InputButtons.NONE;
        if (isActive && FindBodyCenter() is { } center)
        {
            Vector2 toMouse = GetGlobalMousePosition() - new Vector2(center.X, center.Y);
            if (toMouse.LengthSquared() > 1)
                _aim = PlayerInput.AimFromVector(new Vec2(toMouse.X, toMouse.Y));
        }

        if (ButtonFilter != null)
            buttons = ButtonFilter(seq, buttons);
        if (AimProvider != null)
            _aim = AimProvider();

        return new PlayerInput(buttons, _aim);
    }

    private bool IsPlaying() =>
        Session.World.FindSingle<MatchPhase>() is (_, MatchPhase { Kind: MatchPhaseKind.PLAYING });

    private Vec2? FindBodyCenter()
    {
        if (Session.Player is not { } player)
            return null;
        if (player.Body is not { } body)
            return null;
        if (!body.TryGet(out Position position))
            return null;
        return position.Value with { Y = position.Value.Y - SimConfig.PLAYER_HALF_HEIGHT };
    }
}
