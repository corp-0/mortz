using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Participation;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Match.Teams;
using Mortz.Core.Replication;
using Mortz.Core.Sim;
using Mortz.Protocol.Net;
using Mortz.Protocol.Net.Match;
using Mortz.Protocol.Net.Roster;
using Mortz.Protocol.Net.Score;
using Mortz.Protocol.Net.Sim;
using Mortz.Protocol.Replication;
using Mortz.Protocol.Sim.Modifiers;
using Mortz.Protocol.Terrain;
using Mortz.Server.Content;
using Mortz.Server.Hooks;
using Mortz.Server.Match.Events;
using Mortz.Server.Match.Scoring;
using Mortz.Server.Players;
using Serilog;
using ModeRules = Mortz.Core.Match.Configuration.ModeRulesSnapshot;

namespace Mortz.Server.Match.Services;

/// <summary>Turns match state into the wire protocol: transfer ids, replication
/// cadence, payload accounting, and late-join sync.</summary>
public class MatchReplication(
    MatchRuntime runtime,
    Roster roster,
    MapSnapshot map,
    TerrainHistory terrainHistory,
    IServerLink link,
    ILogger log,
    bool printNetStats,
    bool allowJoinInProgress = true)
    : IObserveMatchRoster,
        ILoadPhase,
        IReceiveInputs,
        IObserveMatchUpdate,
        ISyncJip
{
    private readonly ILogger _statsLog = log.ForContext("Area", "stats");
    private long _snapshotPayloadBytes;
    private long _mortarPayloadBytes;
    private long _inputPayloadBytes;
    private int _nextTerrainTransferId;
    private int _rosterRevision;
    private readonly Dictionary<int, byte> _slots = [];
    private readonly ObjectiveWire _objectiveWire = ObjectiveWire.Create(runtime.Config.Rules.Objective);

    public void Sync(Player jipPlayer)
    {
        MatchParticipation participation = runtime.ParticipationOf(jipPlayer);
        link.Send(jipPlayer.PeerId, new MatchParticipationMsg(participation.Seat,
            participation.Activity, participation.Reason, participation.ReturnTick));
        SendCurrentState(jipPlayer);
        // Admission creates the player after bootstrap, so send its spawn now.
        link.SendSnapshot(jipPlayer.PeerId, CaptureSnapshot().SerializeFor(jipPlayer.PeerId, _objectiveWire), -1);
    }

    public void Load(Player player, PhaseLoad load)
    {
        SendWelcome(player, load.Generation, load.Initial);
        if (load.Initial)
            SendCurrentState(player);
    }

    private void SendCurrentState(Player player)
    {
        int peerId = player.PeerId;
        SendScores(peerId);
        SendLiveMortars(peerId);
        if (runtime.Winner is Victor winner)
            SendResult(winner, peerId);
        if (runtime.FinalKill is FinalKillEvent finalKill)
            link.Send(peerId, ToMessage(finalKill));
    }

    public void RosterChanged()
    {
        foreach (int peerId in _slots.Keys.Where(id => !runtime.World.Players.ContainsKey(id)).ToArray())
        {
            _slots.Remove(peerId);
        }
        foreach (int peerId in runtime.World.Players.Keys)
        {
            if (!_slots.ContainsKey(peerId))
                _slots.Add(peerId, Enumerable.Range(1, NetConfig.MAX_PLAYERS)
                    .Select(slot => (byte)slot).First(slot => !_slots.ContainsValue(slot)));
        }
        List<RosterEntry> entries = [];
        foreach (Player player in roster)
        {
            if (!runtime.World.Players.TryGetValue(player.PeerId, out PlayerState state))
                continue;
            entries.Add(new RosterEntry(player.PeerId, player.Name,
                state.Team, _slots[player.PeerId], player.HelmetStyle, player.BodyStyle, player.ArmorColor));
        }

        link.Broadcast(new RosterMsg([.. entries], ++_rosterRevision));
        foreach (RosterEntry entry in entries)
        {
            link.Broadcast(new PlayerModifiersMsg(entry.PeerId,
                ModifierWire.Serialize(runtime.World.Modifiers(entry.PeerId)),
                runtime.World.ModifierRevision(entry.PeerId), runtime.World.ModifierEffectiveTick(entry.PeerId)));
        }
    }

    public void MatchUpdated(in MatchUpdate update)
    {
        // The tick is frozen during the victory lap, so skip the periodic broadcasts.
        if (runtime.Stage == MatchStage.VICTORY_LAP && update.MatchEnded == null)
            return;

        foreach (ModifierChange change in update.ModifierChanges)
        {
            link.Broadcast(new PlayerModifiersMsg(change.PeerId,
                ModifierWire.Serialize(change.Modifiers), change.Revision, change.EffectiveTick));
        }

        // Send before carve/death so clients arm effect suppression first.
        if (update.FinalKill is FinalKillEvent finalKill)
            link.Broadcast(ToMessage(finalKill));

        BroadcastMortarEvents(update.Tick, update.MortarEvents, runtime.World.Players.Count);

        foreach (Explosion explosion in update.Explosions)
        {
            log.Information("mortar exploded at ({X},{Y})", explosion.X, explosion.Y);
            BroadcastCarve(explosion);
        }

        foreach (ShellRetirement retirement in update.ShellRetirements)
        {
            link.Send(retirement.FiredBy, new ShellRetireMsg(retirement.SpawnSeq));
        }

        foreach (Death death in update.Deaths)
        {
            log.Information("player {PeerId} gibbed at ({X},{Y}){Owned:l}", death.PeerId,
                (int)death.Position.X, (int)death.Position.Y, death.Owned ? " (OWNED)" : "");
            link.Broadcast(new DeathMsg(death.PeerId, PackCoordinate((int)death.Position.X),
                PackCoordinate((int)death.Position.Y), update.Tick, death.ShellId));
        }

        foreach (MatchParticipationChange participationChange in update.ParticipationChanges)
        {
            MatchParticipation state = participationChange.State;
            link.Send(participationChange.PeerId, new MatchParticipationMsg(
                state.Seat, state.Activity, state.Reason, state.ReturnTick));
        }

        foreach (ScoredKill elimination in update.Eliminations)
        {
            BroadcastElimination(elimination, runtime.Config.Rules);
        }

        foreach (Judgment judgment in update.GameEvents)
        {
            log.Information("game event {Kind} by {Actor}{Magnitude:l}", judgment.Kind,
                Name(judgment.ActorId), judgment.Magnitude > 0 ? $" x{judgment.Magnitude}" : "");
            link.Broadcast(new GameEventMsg(judgment.Kind, judgment.ActorId, judgment.VictimId,
                judgment.Magnitude, judgment.Detail));
        }

        if (update.Tick % NetConfig.TICKS_PER_SNAPSHOT == 0)
            BroadcastSnapshot();
        if (update.Tick % NetConfig.TICKS_PER_MORTAR_CORRECTION == 0 && runtime.World.Mortars.Count > 0)
            BroadcastMortarCorrections();
        if (printNetStats && update.Tick % SimConfig.TICK_RATE == 0)
            PrintStats(update.Time);

        if (update.MatchEnded is Victor winner)
        {
            log.Information("match over: {Winner} wins", Describe(winner));
            SendResult(winner);
        }
    }

    public void Inputs(Player player, byte[] packet) => _inputPayloadBytes += packet.Length;

    private void SendResult(Victor winner, int? peerId = null)
    {
        MatchEndMsg result = MatchProtocol.Encode(winner, runtime.World.Tick,
            _objectiveWire.Serialize(runtime.Objective));
        if (peerId is int target) link.Send(target, result);
        else link.Broadcast(result);
    }

    private void BroadcastMortarEvents(int tick, IReadOnlyList<SimWorld.MortarEvent> mortarEvents,
        int playerCount)
    {
        if (mortarEvents.Count == 0)
            return;
        foreach (byte[] events in MortarWire.SerializeLifecycleBatches(tick, mortarEvents))
        {
            link.Broadcast(new MortarLifecycleMsg(events));
            _mortarPayloadBytes += (sizeof(int) + events.Length) * playerCount;
        }
    }

    public MatchSnapshot CaptureSnapshot()
    {
        Snapshot simulation = runtime.World.TakeSnapshot(includeMortars: false);
        ReplicatedPlayer[] players =
        [
            .. simulation.Players.Select(player => new ReplicatedPlayer(
                player,
                runtime.PresentationOf(player), _slots[player.PeerId],
                roster.Find(player.PeerId)!.HelmetStyle, roster.Find(player.PeerId)!.BodyStyle, roster.Find(player.PeerId)!.ArmorColor))
        ];
        return new MatchSnapshot(simulation.Tick, players, runtime.Generation, _rosterRevision) { Objective = runtime.Objective };
    }

    private void BroadcastSnapshot()
    {
        MatchSnapshot snapshot = CaptureSnapshot();
        _snapshotPayloadBytes += link.BroadcastSnapshot(
            peerId => snapshot.SerializeFor(peerId, _objectiveWire),
            peerId => runtime.World.Players.TryGetValue(peerId, out PlayerState player)
                ? player.LastInputSeq
                : -1);
    }

    private void BroadcastMortarCorrections()
    {
        byte[] states = MortarWire.SerializeCorrections(runtime.World.Mortars);
        link.Broadcast(new MortarCorrectionMsg(runtime.World.Tick, states));
        _mortarPayloadBytes +=
            (sizeof(int) + sizeof(int) + states.Length) * runtime.World.Players.Count;
    }

    private void BroadcastElimination(ScoredKill kill, ModeRules config)
    {
        DeathScore score = kill.Score;
        EliminationFlags flags = score.Kind switch
        {
            DeathKind.FALL => EliminationFlags.SUICIDE | EliminationFlags.FALL,
            DeathKind.SUICIDE => EliminationFlags.SUICIDE,
            DeathKind.TEAM_KILL => EliminationFlags.TEAM_KILL,
            _ => EliminationFlags.NONE,
        };
        if (kill.Owned)
            flags |= EliminationFlags.OWNED;
        if (kill.FirstBlood)
            flags |= EliminationFlags.FIRST_BLOOD;

        bool suicide = score.Kind is DeathKind.FALL or DeathKind.SUICIDE;
        int killerKills = suicide ? score.Victim.Kills : score.Killer?.Kills ?? 0;
        link.Broadcast(new EliminationMsg(score.KillerId, score.VictimId, flags, killerKills,
            score.Victim.Deaths, score.Reward?.PeerId ?? 0, score.Reward?.Kills ?? 0,
            score.TeamKills.Blue, score.TeamKills.Red));

        string teams = config.Teams
            ? $", teams {score.TeamKills.Blue}-{score.TeamKills.Red}"
            : "";
        if (suicide)
        {
            log.Information("{Victim} suicides ({Kills} kills, {Deaths} deaths{Teams:l})",
                Name(score.VictimId), score.Victim.Kills, score.Victim.Deaths, teams);
        }
        else
        {
            log.Information("{Killer} killed {Victim} ({Kills} kills{Teams:l})",
                Name(score.KillerId), Name(score.VictimId), killerKills, teams);
        }
    }

    private string Describe(Victor victor) => victor switch
    {
        Victor.Team team => Teams.Name(team.Value),
        Victor.Player player => Name(player.PeerId),
        _ => throw new ArgumentOutOfRangeException(nameof(victor)),
    };

    private void SendWelcome(Player player, int generation, bool initialPhase)
    {
        int peerId = player.PeerId;
        TerrainSyncPayload terrain = terrainHistory.Build(runtime.World.Terrain);
        if (terrain.Data.Length > NetConfig.MAX_TERRAIN_SYNC_BYTES)
            throw new InvalidDataException($"Terrain sync is too large: {terrain.Data.Length} bytes.");
        int chunkCount = Math.Max(1,
            (terrain.Data.Length + NetConfig.TERRAIN_CHUNK_BYTES - 1) / NetConfig.TERRAIN_CHUNK_BYTES);
        int transferId = ++_nextTerrainTransferId;
        MatchParticipation participation = initialPhase
            ? runtime.ParticipationOf(player)
            : allowJoinInProgress ? MatchParticipation.Active : MatchParticipation.JipSpectator;
        MatchSnapshot initialSnapshot = CaptureSnapshot();
        int ack = runtime.World.Players.TryGetValue(peerId, out PlayerState state)
            ? state.LastInputSeq
            : -1;
        // The readiness gate holds the roster, so bootstrap must carry full peer IDs.
        link.Send(peerId, new MatchLoadMsg(map.MapId, map.Hash, runtime.Config.ToBytes(),
            (byte)terrain.Encoding, transferId, terrain.Data.Length, checked((short)chunkCount),
            participation.Seat, participation.Activity, participation.Reason,
            participation.ReturnTick, initialSnapshot.Serialize(_objectiveWire), ack, generation));
        for (int i = 0; i < chunkCount; i++)
        {
            int offset = i * NetConfig.TERRAIN_CHUNK_BYTES;
            int length = Math.Min(NetConfig.TERRAIN_CHUNK_BYTES, terrain.Data.Length - offset);
            byte[] chunk = terrain.Data.AsSpan(offset, Math.Max(0, length)).ToArray();
            link.Send(peerId, new TerrainChunkMsg(transferId, (short)i, (short)chunkCount, chunk));
        }

        log.Information(
            "terrain sync to {PeerId}: {Encoding}, {Bytes} B in {Chunks} chunk(s), {Carves} carve(s)",
            peerId, terrain.Encoding, terrain.Data.Length, chunkCount,
            terrainHistory.CarveCount);
    }

    private void SendScores(int peerId)
    {
        ScoreRow[] rows =
        [
            .. runtime.ScoreRows()
                .Select(row => new ScoreRow(row.Player.PeerId, row.Score.Kills, row.Score.Deaths))
        ];
        link.Send(peerId, new ScoreSyncMsg(
            rows, runtime.TeamKills.Blue, runtime.TeamKills.Red));
    }

    private void SendLiveMortars(int peerId)
    {
        if (runtime.World.Mortars.Count == 0)
            return;
        SimWorld.MortarEvent[] spawns =
        [
            .. runtime.World.Mortars
                .Select(mortar => new SimWorld.MortarEvent(SimWorld.MortarEventKind.SPAWN, mortar))
        ];
        foreach (byte[] events in MortarWire.SerializeLifecycleBatches(runtime.World.Tick, spawns))
        {
            link.Send(peerId, new MortarLifecycleMsg(events));
            _mortarPayloadBytes += sizeof(int) + events.Length;
        }
    }


    private string Name(int peerId) => roster.Find(peerId)?.Name ?? $"peer {peerId}";

    private void BroadcastCarve(Explosion explosion) =>
        link.Broadcast(new CarveMsg(PackCoordinate(explosion.X), PackCoordinate(explosion.Y),
            PackRadius(explosion.Radius), explosion.OwnerId, explosion.SpawnSeq, runtime.World.Tick, explosion.ShellId));

    private void PrintStats(ServerTime time)
    {
        WireStats wire = link.PopWireStats();
        string peers = string.Join(" ", runtime.World.Players.Keys.Select(peerId =>
            $"peer={peerId} pending={runtime.World.PendingInputs(peerId)} " +
            $"ack={runtime.World.Players[peerId].LastInputSeq}"));
        _statsLog.Information(
            "ms={Ms} tick={Tick} sent={SentBytes:F0}B/{SentPackets:F0}pk " +
            "recv={RecvBytes:F0}B/{RecvPackets:F0}pk snap_app={SnapshotBytes}B " +
            "mortar_app={MortarBytes}B input_app={InputBytes}B {Peers:l}",
            time.Ms, runtime.World.Tick, wire.SentBytes, wire.SentPackets, wire.RecvBytes,
            wire.RecvPackets, _snapshotPayloadBytes, _mortarPayloadBytes, _inputPayloadBytes,
            peers);
        _snapshotPayloadBytes = 0;
        _mortarPayloadBytes = 0;
        _inputPayloadBytes = 0;
    }

    private static short PackCoordinate(int value) =>
        (short)Math.Clamp(value, short.MinValue, short.MaxValue);

    private static byte PackRadius(int value) =>
        (byte)Math.Clamp(value, 0, byte.MaxValue);

    private static FinalKillMsg ToMessage(FinalKillEvent finalKill)
    {
        DeathKind kind = finalKill.Kill.Score.Kind;
        FinalKillFlags flags = kind switch
        {
            DeathKind.FALL => FinalKillFlags.FALL,
            DeathKind.SUICIDE => FinalKillFlags.SUICIDE,
            DeathKind.TEAM_KILL => FinalKillFlags.TEAM_KILL,
            _ => FinalKillFlags.NONE,
        };
        if (finalKill.Kill.Owned)
            flags |= FinalKillFlags.OWNED;

        Death death = finalKill.Death;
        Explosion? explosion = finalKill.Explosion;
        if (explosion != null)
            flags |= FinalKillFlags.EXPLOSION;
        int impactX = explosion?.X ?? (int)death.Position.X;
        int impactY = explosion?.Y ?? (int)death.Position.Y;
        return new FinalKillMsg(
            finalKill.Tick,
            finalKill.Kill.Score.KillerId,
            finalKill.Kill.Score.VictimId,
            flags,
            PackCoordinate((int)death.Position.X),
            PackCoordinate((int)death.Position.Y),
            PackCoordinate(impactX),
            PackCoordinate(impactY),
            PackRadius(explosion?.Radius ?? 0), death.ShellId, explosion?.SpawnSeq ?? -1);
    }
}
