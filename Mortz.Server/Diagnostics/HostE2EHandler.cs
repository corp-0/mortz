#if MORTZ_E2E
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Objectives;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Sim;
using Mortz.E2E.Protocol;
using Death = Mortz.Core.Components.Death;

namespace Mortz.Server.Diagnostics;

public sealed class HostE2EHandler : IE2EHandler
{
    private readonly List<Action<World>> _writes = [];
    private readonly List<Action<World>> _answers = [];
    private readonly Dictionary<EntityId, string> _players = [];
    private E2EPhase _phase = E2EPhase.LOBBY;
    private bool _isDecided;

    public E2EProcessRole Role => E2EProcessRole.SERVER;

    public IE2EResponder? Responder { get; set; }

    public void OnListening(int gamePort, int queryPort) =>
        Responder?.Emit(new ServerListeningEvent(gamePort, queryPort));

    public void Handle(E2ERequest request, IE2EResponder responder)
    {
        switch (request)
        {
            case ServerStateRequest state:
                _answers.Add(world => responder.Respond(ReadState(world, state.Id)));
                return;
            case MatchSetupRequest setup:
                InMatch(setup.Id, responder, () => _answers.Add(world => responder.Respond(ReadSetup(world, setup.Id))));
                return;
            case PlacePlayerRequest place:
                InMatch(place.Id, responder, () => Place(place, responder));
                return;
            case DamagePlayerRequest damage:
                InMatch(damage.Id, responder, () => Damage(damage, responder));
                return;
            default:
                responder.Respond(new CommandFailedResponse(request.Id, E2EError.UNKNOWN_COMMAND,
                    $"The server has no handler for {request.GetType().Name}."));
                return;
        }
    }

    public void BeforeStep(World world)
    {
        foreach (Action<World> write in _writes)
        {
            write(world);
        }

        _writes.Clear();
    }

    public void AfterStep(World world)
    {
        foreach (Action<World> answer in _answers)
        {
            answer(world);
        }

        _answers.Clear();
        Observe(world);
    }

    private void InMatch(Guid id, IE2EResponder responder, Action enqueue)
    {
        if (_phase != E2EPhase.MATCH)
        {
            responder.Respond(new CommandFailedResponse(id, E2EError.INVALID_STATE, "The server is not in a match."));
            return;
        }

        enqueue();
    }

    private void Place(PlacePlayerRequest place, IE2EResponder responder)
    {
        string? error = null;
        _writes.Add(world =>
        {
            if (FindBody(world, place.PeerId) is not { } body)
            {
                error = $"Unknown peer {place.PeerId}.";
                return;
            }

            if (body.Has<SpawnRequested>())
            {
                error = $"Player {place.PeerId} has not spawned yet.";
                return;
            }

            if (body.Has<Dead>())
            {
                error = $"Player {place.PeerId} is dead.";
                return;
            }

            body.Set(new Position(place.Position));
            body.Set(new Velocity(Vec2.Zero));
            body.RemoveIfPresent<DashCooldown>();
            foreach (Entity hook in body.TargetedBy<Thrower>())
            {
                hook.Despawn();
            }
        });
        _answers.Add(world =>
        {
            if (error is not null)
                responder.Respond(new CommandFailedResponse(place.Id, E2EError.INVALID_STATE, error));
            else
                responder.Respond(new PlayerPlacedResponse(place.Id, world.Tick));
        });
    }

    private void Damage(DamagePlayerRequest damage, IE2EResponder responder)
    {
        string? error = null;
        _writes.Add(world =>
        {
            if (FindBody(world, damage.PeerId) is not { } body)
            {
                error = $"Unknown peer {damage.PeerId}.";
                return;
            }

            if (body.Has<SpawnRequested>())
            {
                error = $"Player {damage.PeerId} has not spawned yet.";
                return;
            }

            Entity hit = world.Spawn();
            hit.Set(new Damage(damage.Amount));
            hit.Relate<Recipient>(body);
        });
        _answers.Add(world =>
        {
            if (error is not null || FindBody(world, damage.PeerId) is not { } body)
            {
                responder.Respond(new CommandFailedResponse(damage.Id, E2EError.INVALID_STATE,
                    error ?? $"Unknown peer {damage.PeerId}."));
                return;
            }

            int health = body.Find<Health>()?.Value ?? 0;
            responder.Respond(new PlayerDamagedResponse(damage.Id, health, body.Has<Dead>(), world.Tick));
        });
    }

    private ServerStateResponse ReadState(World world, Guid id)
    {
        List<E2EServerPlayer> players = [];
        foreach ((Entity player, PlayerName name) in world.Query<PlayerName>())
        {
            if (_phase == E2EPhase.LOBBY)
            {
                players.Add(new E2EServerPlayer(player.Id.Value, name.Value, Vec2.Zero, Vec2.Zero, 0, 0));
                continue;
            }

            if (FindBody(world, player.Id.Value) is not { } body || !body.Has<Position>())
                continue;

            int respawn = 0;
            if (body.Find<RespawnTimer>() is { } timer)
                respawn = Math.Max(0, timer.Until - world.Tick);
            players.Add(new E2EServerPlayer(player.Id.Value, name.Value, body.Get<Position>().Value,
                body.Get<Velocity>().Value, body.Get<Health>().Value, respawn));
        }

        return new ServerStateResponse(id, _phase, world.Tick, [.. players])
        {
            Objective = DeadlockReadout.Read(world),
        };
    }

    private static MatchSetupResponse ReadSetup(World world, Guid id)
    {
        Entity match = world.GetSingle<MatchPhase>().Entity;
        MatchConfigSnapshot config = new(match.Get<ModeRulesSetting>().Value, match.Get<PhysicsSetting>().Value,
            match.Get<CombatSetting>().Value);
        return new MatchSetupResponse(id, config.ToMutable().ToBytes(), world.Terrain!.Width, world.Terrain.Height);
    }

    private void Observe(World world)
    {
        ObservePlayers(world);
        E2EPhase phase = ReadPhase(world);
        if (phase != _phase)
        {
            _phase = phase;
            _isDecided = false;
            Responder?.Emit(new PhaseChangedEvent(phase));
        }

        if (_phase != E2EPhase.MATCH)
            return;
        if (world.FindSingle<MatchPhase>() is not (Entity match, MatchPhase matchPhase))
            return;
        if (matchPhase.Kind == MatchPhaseKind.PLAYING && HasPlayedWholeSecond(match, world.Tick))
            Responder?.Emit(new MatchTickEvent(world.Tick));
        foreach ((Entity death, Death _) in world.Query<Death>())
        {
            if (!death.Has<Transient>())
                continue;
            int victim = death.FindTarget<Victim>()?.Id.Value ?? 0;
            int killer = death.FindTarget<Actor>()?.Id.Value ?? victim;
            bool isSuicide = death.Find<DeathCause>()?.Kind == DeathKind.SUICIDE;
            Responder?.Emit(new EliminationEvent(world.Tick, killer, victim, isSuicide));
        }

        if (_isDecided || match.FindTarget<Winner>() is not { } winner)
            return;
        _isDecided = true;
        if (winner.TryGet(out TeamSide side))
            Responder?.Emit(new MatchEndedEvent(world.Tick, E2EVictorKind.TEAM, (int)side.Value));
        else
            Responder?.Emit(new MatchEndedEvent(world.Tick, E2EVictorKind.PLAYER, winner.Id.Value));
    }

    private E2EPhase ReadPhase(World world)
    {
        if (world.FindSingle<MatchPhase>() is not (_, MatchPhase matchPhase))
            return E2EPhase.LOBBY;
        if (_phase == E2EPhase.MATCH)
            return E2EPhase.MATCH;
        if (matchPhase.Kind != MatchPhaseKind.PLAYING)
            return E2EPhase.LOBBY;
        if (world.Query<SpawnRequested>().Count > 0)
            return E2EPhase.LOBBY;
        return E2EPhase.MATCH;
    }

    private static bool HasPlayedWholeSecond(Entity match, int tick)
    {
        int played = tick - match.Get<PlayStart>().Tick;
        return played > 0 && played % SimConfig.TICK_RATE == 0;
    }

    private void ObservePlayers(World world)
    {
        HashSet<EntityId> present = [];
        foreach ((Entity player, PlayerName name) in world.Query<PlayerName>())
        {
            present.Add(player.Id);
            if (_players.TryAdd(player.Id, name.Value))
                Responder?.Emit(new PlayerJoinedEvent(player.Id.Value, name.Value, _phase));
        }

        foreach (EntityId gone in _players.Keys.Where(id => !present.Contains(id)).ToList())
        {
            _players.Remove(gone);
            Responder?.Emit(new PlayerLeftEvent(gone.Value, _phase));
        }
    }

    private static Entity? FindBody(World world, int player)
    {
        Entity entity = world[new EntityId(player)];
        if (!entity.Exists)
            return null;
        return entity.Body;
    }
}
#endif
