#if TOOLS
using Godot;
using Mortz.Client.Match;
using Mortz.Client.Net;
using Mortz.Client.Presentation;
using Mortz.Client.Session;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Objectives;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Sim;
using Mortz.E2E.Protocol;
using Death = Mortz.Core.Components.Death;

namespace Mortz.Client.E2E;

public partial class ClientE2EHandler : Node, IE2EHandler, IE2EClientBridge
{
    private const int SNAPSHOT_STRIDE = 15;

    private E2EDriver _driver = null!;
    private NetworkManager _network = null!;
    private IE2EResponder? _responder;
    private ClientSession? _session;
    private LocalPlayerController? _player;
    private BotInputScript? _script;
    private int _lastSequence = -1;
    private int _lastEmittedTick = int.MinValue;
    private int _lastRoster = -1;
    private bool _isDecided;
    private DeadlockObjectiveState? _objective;
    private int _objectiveTick;
    private byte _aim;

    public E2EProcessRole Role => E2EProcessRole.CLIENT;

    /// <summary>Must be called right after instantiating, before entering the tree.</summary>
    public void Initialize(E2EDriver driver, NetworkManager network)
    {
        _driver = driver;
        _network = network;
    }

    public override void _Ready()
    {
        if (!E2ELaunch.Enabled)
            return;
        _responder = _driver.Responder;
        _network.ConnectionFailed += OnConnectionFailed;
        _network.Disconnected += OnDisconnected;
        _driver.Attach(this);
    }

    public override void _ExitTree()
    {
        if (!E2ELaunch.Enabled)
            return;
        _network.ConnectionFailed -= OnConnectionFailed;
        _network.Disconnected -= OnDisconnected;
        DetachSession();
    }

    public void AttachSession(ClientSession session)
    {
        DetachSession();
        _session = session;
        _lastRoster = -1;
        session.WorldChanged += OnWorldChanged;
        if (session.Player is { } player)
            _responder?.Emit(new ConnectedEvent(player.Id.Value));
        else
            _responder?.Emit(new ConnectedEvent(_network.AcceptedPlayer));
    }

    public void DetachSession()
    {
        if (_session is null)
            return;
        _session.WorldChanged -= OnWorldChanged;
        _session = null;
    }

    public void AttachMatch(GameView view, LocalPlayerController player)
    {
        _player = player;
        _lastEmittedTick = int.MinValue;
        _isDecided = false;
        _responder?.Emit(new MatchEnteredEvent(view.MapId));
    }

    public void DetachMatch()
    {
        Uninstall();
        _player = null;
    }

    public void Handle(E2ERequest request, IE2EResponder responder)
    {
        switch (request)
        {
            case SetReadyRequest ready:
                _session?.Send(new SetReady(ready.Ready));
                responder.Respond(new ReadySentResponse(ready.Id));
                return;
            case RunInputPlanRequest run:
                RunPlan(run, responder);
                return;
            case ClientStateRequest state:
                ReadState(state, responder);
                return;
            default:
                responder.Respond(new CommandFailedResponse(request.Id, E2EError.UNKNOWN_COMMAND,
                    $"The client has no handler for {request.GetType().Name}."));
                return;
        }
    }

    private void RunPlan(RunInputPlanRequest request, IE2EResponder responder)
    {
        if (_player is not LocalPlayerController player)
        {
            responder.Respond(new CommandFailedResponse(request.Id, E2EError.INVALID_STATE,
                "The client is not in a match."));
            return;
        }

        if (_script is BotInputScript replaced)
            _responder?.Emit(new InputPlanCancelledEvent(replaced.PlanId, _lastSequence));
        BotInputScript script = new(request.Plan, player.NextSeq);
        _script = script;
        _lastSequence = script.FirstSequence - 1;
        player.ButtonFilter = Filter;
        player.AimProvider = () => _aim;
        responder.Respond(new InputPlanAcceptedResponse(request.Id, script.PlanId));
        _responder?.Emit(new InputPlanStartedEvent(script.PlanId, script.FirstSequence));
    }

    private void ReadState(ClientStateRequest request, IE2EResponder responder)
    {
        if (_player is null || _session is not { } session || session.World.FindSingle<MatchPhase>() is null)
        {
            responder.Respond(new CommandFailedResponse(request.Id, E2EError.INVALID_STATE,
                "The client has no applied snapshot yet."));
            return;
        }

        World world = session.World;
        Vec2 predicted = Vec2.Zero;
        if (FindBody(session.Player) is { } body && body.TryGet(out Position position))
            predicted = position.Value;
        responder.Respond(new ClientStateResponse(request.Id, world.Tick, predicted, Observe(world))
        {
            Objective = DeadlockReadout.Read(world),
            ObjectiveTick = _objectiveTick,
            Participation = Participation.Read(session.Player),
            Team = session.Player?.FindTarget<Squad>()?.Find<TeamSide>()?.Value,
        });
    }

    private InputButtons Filter(int sequence, InputButtons sampled)
    {
        if (_script is not BotInputScript script)
            return sampled;
        _lastSequence = sequence;
        if (script.IsDone(sequence))
        {
            Uninstall();
            _responder?.Emit(new InputPlanCompletedEvent(script.PlanId, script.LastSequence));
            return sampled;
        }

        _aim = script.AimAt(sequence);
        return script.ButtonsAt(sequence);
    }

    private void Uninstall()
    {
        _script = null;
        if (_player is not LocalPlayerController player)
            return;
        player.ButtonFilter = null;
        player.AimProvider = null;
    }

    private void OnConnectionFailed() => _responder?.Emit(new ConnectionFailedEvent());

    private void OnDisconnected() => _responder?.Emit(new DisconnectedEvent());

    private void OnWorldChanged(Dirty changed)
    {
        if (_session is not { } session)
            return;
        World world = session.World;
        DeadlockObjectiveState? objective = DeadlockReadout.Read(world);
        if (objective != _objective)
        {
            _objective = objective;
            _objectiveTick = world.Tick;
        }

        if (world.FindSingle<MatchPhase>() is not (Entity match, _))
        {
            ReportRoster(world);
            return;
        }

        _lastRoster = -1;
        foreach (EntityId id in changed.Spawns)
        {
            Entity entity = world[id];
            if (!entity.Has<Death>())
                continue;
            int victim = entity.FindTarget<Victim>()?.Id.Value ?? 0;
            int killer = entity.FindTarget<Actor>()?.Id.Value ?? victim;
            bool isSuicide = entity.Find<DeathCause>()?.Kind == DeathKind.SUICIDE;
            _responder?.Emit(new EliminationObservedEvent(world.Tick, killer, victim, isSuicide));
        }

        if (!_isDecided && match.FindTarget<Winner>() is { } winner)
        {
            _isDecided = true;
            if (winner.TryGet(out TeamSide side))
                _responder?.Emit(new MatchEndObservedEvent(E2EVictorKind.TEAM, (int)side.Value));
            else
                _responder?.Emit(new MatchEndObservedEvent(E2EVictorKind.PLAYER, winner.Id.Value));
        }

        if (_player is null)
            return;
        if (_lastEmittedTick != int.MinValue && world.Tick - _lastEmittedTick < SNAPSHOT_STRIDE)
            return;
        _lastEmittedTick = world.Tick;
        _responder?.Emit(new SnapshotObservedEvent(world.Tick, Observe(world)));
    }

    private void ReportRoster(World world)
    {
        int count = world.Query<PlayerName>().Count;
        if (count == _lastRoster)
            return;
        _lastRoster = count;
        _responder?.Emit(new LobbyRosterObservedEvent(count));
    }

    private static E2EObservedPlayer[] Observe(World world)
    {
        List<E2EObservedPlayer> players = [];
        foreach ((Entity body, Position position) in world.Query<Position>())
        {
            if (body.FindTarget<Owner>() is not { } player)
                continue;
            players.Add(new E2EObservedPlayer(player.Id.Value, position.Value, body.Find<Health>()?.Value ?? 0));
        }

        return [.. players];
    }

    private static Entity? FindBody(Entity? player)
    {
        if (player is not { } who)
            return null;
        return who.Body;
    }
}
#endif
