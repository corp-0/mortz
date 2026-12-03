using System.Collections.Immutable;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Mortz.Content;
using Mortz.Core.Auth;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Systems;
using Mortz.Core.Terrain;
using Mortz.Protocol.Input;
using Mortz.Protocol.Net;
using Mortz.Protocol.Net.Abuse;
using Mortz.Protocol.Net.Query;
using Mortz.Protocol.Net.Stats;
using Mortz.Server.Players;
using Serilog;

namespace Mortz.Server.Host;

public sealed class ServerHost : IGameFrames, IDisposable
{
    public const int FRAME_INTERVAL = 2;
    public const int PING_INTERVAL = SimConfig.TICK_RATE;

    private const double CHAT_BURST = 5;
    private const double CHAT_PER_SECOND = 1;
    private const int IPV6_HOST_BYTES = 8;

    private readonly ServerBoot _boot;
    private readonly IHostTransport _transport;
    private readonly IMapSource _maps;
    private readonly IScenarioStore _scenarios;
    private readonly ILogger _log;
    private readonly ILogger _statsLog;
    private readonly Func<ulong> _clock;
    private readonly string _version;
    private readonly World _world = new();
    private readonly Steps _steps = new();
    private readonly Replicator _replicator = new();
    private readonly SortedDictionary<int, Peer> _peers = [];
    private readonly Dictionary<int, Player> _players = [];
    private readonly List<PendingCommand> _commands = [];
    private readonly List<PendingRefusal> _refusals = [];
    private readonly Dictionary<int, byte[]> _stateFramesByAck = [];
    private long _deltaBytes;
    private long _stateBytes;
    private long _inputBytes;

    public ServerHost(ServerBoot boot, IHostTransport transport, IMapSource maps, IScenarioStore scenarios,
        ILogger log, Func<ulong> clock, string version)
    {
        _boot = boot;
        _transport = transport;
        _maps = maps;
        _scenarios = scenarios;
        _log = log;
        _statsLog = log.ForContext("Area", "stats");
        _clock = clock;
        _version = version;
        OpenSession();
    }

    public int Tick => _world.Tick;

    public int PlayerCount => _peers.Count;

    public IEnumerable<Player> PublicationPlayers => _players.Values;

    public Action<World>? AfterStep { get; set; }

    public Action<World>? BeforeStep { get; set; }

    internal World World => _world;

    public int Admit(Player player)
    {
        Entity entity = _world.Spawn();
        entity.Set(new PlayerName(player.Name));
        entity.Set(player.Appearance);
        entity.Set(new Origin(FindOrigin(player)));
        entity.Set(new Arriving());
        _peers[player.PeerId] = new Peer(entity.Id);
        _players[player.PeerId] = player;
        _log.Information("peer {PeerId} joined as {Player} '{Name}'", player.PeerId, entity.Id, player.Name);
        return entity.Id.Value;
    }

    public void Depart(int peerId)
    {
        _players.Remove(peerId);
        if (!_peers.Remove(peerId, out Peer? peer))
            return;
        Entity player = _world[peer.Player];
        if (player.Exists)
            player.Set(new Leaving());
    }

    public void Inputs(int peerId, byte[] packet)
    {
        if (!_peers.TryGetValue(peerId, out Peer? peer))
            return;
        _inputBytes += packet.Length;
        if (!InputPacket.TryDecode(packet, out List<(int Seq, PlayerInput Input)> inputs, out int ack))
            return;
        if (ack > peer.Ack && ack <= _world.Tick)
            peer.Ack = ack;
        if (!IsPlaying() || FindBody(peer) is not { } body)
            return;
        ImmutableArray<ConsumedInput> waiting = body.Find<InputInbox>()?.Inputs ?? [];
        ImmutableArray<ConsumedInput>.Builder inbox = waiting.ToBuilder();
        foreach ((int seq, PlayerInput input) in inputs)
        {
            inbox.Add(new ConsumedInput(seq, input));
        }

        body.Set(new InputInbox(inbox.ToImmutable()));
    }

    public void Command(int peerId, byte[] frame)
    {
        if (!_peers.TryGetValue(peerId, out Peer? peer))
            return;
        if (CommandFrames.TryDecode(frame) is not { } command)
            return;
        PlainKind kind = (PlainKind)command.Command.Kind();
        bool isAdminCommand = Registry.AdminCommands.Contains(kind);
        if (isAdminCommand && IsSignedByAdmin(peer, command))
        {
            _commands.Add(new PendingCommand(peer.Player, command.Seq, command.Command));
            return;
        }

        if (!TrySpendBudget(peer, kind))
            return;
        if (isAdminCommand)
        {
            _refusals.Add(new PendingRefusal(peer.Player, command.Seq,
                "Admin access required. Authenticate with admin <password> in the console."));
            return;
        }

        _commands.Add(new PendingCommand(peer.Player, command.Seq, command.Command));
    }

    public void Step()
    {
        _world.Tick++;
        BeforeStep?.Invoke(_world);
        StageContext context = StageContext.ForServer(_world, _maps, _scenarios);
        _steps.RunStep(context);
        RunCommands(context);
        AfterStep?.Invoke(_world);
        Replicate();
        if (_world.Tick % PING_INTERVAL == 0)
            PublishPings();
        if (_boot.NetStats && _world.Tick % SimConfig.TICK_RATE == 0)
            LogNetStats();
    }

    public ServerInfo Describe()
    {
        Entity session = _world.GetSingle<Session>().Entity;
        return new ServerInfo(
            _boot.Name,
            FindModeId(session),
            session.Get<MapChoice>().Name,
            _peers.Count,
            NetConfig.MAX_PLAYERS,
            _world.FindSingle<MatchPhase>() is null,
            session.Has<JoinInProgress>(),
            _boot.GamePort,
            NetConfig.PROTOCOL_VERSION,
            Registry.SCHEMA_HASH,
            NetConfig.GAME_APP_ID,
            _version,
            ServerId: _boot.ServerId);
    }

    public void Dispose() => _world.Dispose();

    private string FindOrigin(Player player)
    {
        if (_transport.FindRemoteAddress(player.PeerId) is { } address)
            return DescribeNetwork(address);
        if (player.Account is { } account)
            return $"{account.Provider}:{account.AccountId}";
        return $"peer:{player.PeerId}";
    }

    private static string DescribeNetwork(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            return address.MapToIPv4().ToString();
        if (address.AddressFamily != AddressFamily.InterNetworkV6)
            return address.ToString();
        byte[] bytes = address.GetAddressBytes();
        Array.Clear(bytes, IPV6_HOST_BYTES, IPV6_HOST_BYTES);
        return $"{new IPAddress(bytes)}/64";
    }

    private void OpenSession()
    {
        _world.LoadMap(_boot.Map);
        Entity session = _world.Spawn();
        session.Set(new Session());
        WriteConfig(session, _boot.Rules.ToSnapshot());
        session.Set(new MapChoice(_boot.Map.MapId, _boot.Map.DisplayName, _boot.Map.Hash));
        session.Set(new VictoryLapLength(_boot.VictoryLapTicks));
        session.Set(new DiceState((ulong)_boot.Seed));
        if (_boot.AllowJoinInProgress)
            session.Set(new JoinInProgress());
        if (_boot.AdminPassword.Length > 0)
            session.Set(new AdminPassword(_boot.AdminPassword));
        if (_boot.Cheats)
            session.Set(new CheatRules());
        SpawnModeOptions(_boot.Catalog);
        SpawnMapOptions(_boot.Catalog);
    }

    private void SpawnModeOptions(ContentCatalog catalog)
    {
        foreach ((string id, ResolvedContent<GameModeManifest> resolved) in catalog.Modes
                     .OrderBy(pair => pair.Value.Winner.Manifest.Name, StringComparer.Ordinal)
                     .ThenBy(pair => pair.Key, StringComparer.Ordinal))
        {
            GameModeManifest manifest = resolved.Winner.Manifest;
            Entity mode = _world.Spawn();
            mode.Set(new ModeOption(id, manifest.Name));
            WriteConfig(mode, manifest.ToMatchConfigSnapshot());
        }
    }

    private void SpawnMapOptions(ContentCatalog catalog)
    {
        bool hasBootMap = false;
        foreach ((string id, ResolvedContent<MapManifest> resolved) in catalog.Maps
                     .OrderBy(pair => pair.Value.Winner.Manifest.Name, StringComparer.Ordinal)
                     .ThenBy(pair => pair.Key, StringComparer.Ordinal))
        {
            Entity map = _world.Spawn();
            map.Set(new MapOption(id, resolved.Winner.Manifest.Name));
            hasBootMap |= id == _boot.Map.MapId;
        }

        if (hasBootMap)
            return;
        Entity boot = _world.Spawn();
        boot.Set(new MapOption(_boot.Map.MapId, _boot.Map.DisplayName));
    }

    private static void WriteConfig(Entity holder, MatchConfigSnapshot config)
    {
        MatchConfig clamped = config.ToMutable();
        clamped.Clamp();
        MatchConfigSnapshot written = clamped.ToSnapshot();
        holder.Set(new ModeRulesSetting(written.Rules));
        holder.Set(new PhysicsSetting(written.Physics));
        holder.Set(new CombatSetting(written.Combat));
    }

    private string FindModeId(Entity session)
    {
        ModeRulesSnapshot rules = session.Get<ModeRulesSetting>().Value;
        string? found = null;
        foreach ((Entity _, ModeOption option, ModeRulesSetting mode) in _world.Query<ModeOption, ModeRulesSetting>())
        {
            if (!GameModes.IsSameMode(mode.Value, rules))
                continue;
            if (found is not null)
                return "custom";
            found = option.Id;
        }

        return found ?? "custom";
    }

    private bool IsPlaying() =>
        _world.FindSingle<MatchPhase>() is (_, MatchPhase { Kind: MatchPhaseKind.PLAYING });

    private Entity? FindBody(Peer peer)
    {
        Entity player = _world[peer.Player];
        if (!player.Exists)
            return null;
        return player.Body;
    }

    private void RunCommands(StageContext context)
    {
        foreach (PendingCommand command in _commands)
        {
            Entity issuer = _world[command.Player];
            if (!issuer.Exists)
                continue;
            string? refusal;
            try
            {
                refusal = _steps.Issue(context, issuer, command.Value, command.Seq);
            }
            catch (Exception exception)
            {
                _log.Error(exception, "{Player} {Command} threw and was rewound", issuer.Id, command.Value.Kind().Name);
                Refuse(new PendingRefusal(issuer.Id, command.Seq, "That command failed on the server."));
                continue;
            }

            if (refusal is not null)
                _log.Debug("{Player} refused {Command}: {Reason}", issuer.Id, command.Value.Kind().Name, refusal);
        }

        _commands.Clear();
        foreach (PendingRefusal refusal in _refusals)
        {
            Refuse(refusal);
        }

        _refusals.Clear();
    }

    private void Replicate()
    {
        Dirty dirty = _world.TakeDirty();
        _world.TrimJournal(_world.JournalMark);
        WorldDelta delta = _replicator.Delta(_world, dirty);
        List<byte[]> deltaFrames = [];
        if (delta.Changes.Length > 0)
            deltaFrames = WireFrame.WrapDelta(ChangeCodec.Encode(delta));
        bool isFrameTick = _world.Tick % FRAME_INTERVAL == 0;
        _stateFramesByAck.Clear();
        List<int> overflowing = [];
        foreach ((int peerId, Peer peer) in _peers)
        {
            if (!peer.IsProjected)
            {
                SendProjection(peerId);
                peer.IsProjected = true;
                peer.Ack = _world.Tick;
                continue;
            }

            SendReliable(peerId, deltaFrames);
            _deltaBytes += CountBytes(deltaFrames);
            if (!isFrameTick)
                continue;
            byte[] stateFrame = EncodeStateFrame(peer.Ack);
            if (stateFrame.Length > WireFrame.MAX_UNRELIABLE_BYTES)
            {
                _log.Warning("peer {PeerId} acked tick {Ack} of {Tick}; its state frame of {Bytes} bytes exceeds {Limit}",
                    peerId, peer.Ack, _world.Tick, stateFrame.Length, WireFrame.MAX_UNRELIABLE_BYTES);
                overflowing.Add(peerId);
                continue;
            }

            _transport.SendFrame(peerId, stateFrame, false);
            _stateBytes += stateFrame.Length;
        }

        foreach (int peerId in overflowing)
        {
            _transport.Disconnect(peerId, "too far behind on world state");
        }
    }

    private void SendProjection(int peerId)
    {
        WorldDelta projection = Replicator.Projection(_world);
        List<byte[]> frames = WireFrame.WrapDelta(ChangeCodec.Encode(projection));
        SendReliable(peerId, frames);
        string terrainEncoding = "none";
        int terrainBytes = 0;
        foreach (EntityChange change in projection.Changes)
        {
            if (change is not TerrainState terrain)
                continue;
            terrainEncoding = terrain.Encoding.ToString();
            terrainBytes = terrain.Data.Length;
        }

        _log.Information("projection to {PeerId}: {Bytes} B in {Frames} frame(s), terrain {Encoding} {TerrainBytes} B",
            peerId, CountBytes(frames), frames.Count, terrainEncoding, terrainBytes);
    }

    private static long CountBytes(List<byte[]> frames)
    {
        long total = 0;
        foreach (byte[] frame in frames)
        {
            total += frame.Length;
        }

        return total;
    }

    private void LogNetStats()
    {
        WireStats wire = _transport.PopWireStats();
        List<string> peers = [];
        foreach ((int peerId, Peer peer) in _peers)
        {
            peers.Add($"peer={peerId} lag={_world.Tick - peer.Ack}");
        }

        _statsLog.Information(
            "tick={Tick} sent={SentBytes:F0}B/{SentPackets:F0}pk recv={RecvBytes:F0}B/{RecvPackets:F0}pk " +
            "delta_app={DeltaBytes}B state_app={StateBytes}B input_app={InputBytes}B {Peers:l}",
            _world.Tick, wire.SentBytes, wire.SentPackets, wire.RecvBytes, wire.RecvPackets,
            _deltaBytes, _stateBytes, _inputBytes, string.Join(" ", peers));
        _deltaBytes = 0;
        _stateBytes = 0;
        _inputBytes = 0;
    }

    private byte[] EncodeStateFrame(int ack)
    {
        if (_stateFramesByAck.TryGetValue(ack, out byte[]? encoded))
            return encoded;
        StateFrame frame = _replicator.Frame(_world, ack);
        byte[] stateFrame = WireFrame.Wrap(WireKind.STATE, ChangeCodec.Encode(frame));
        _stateFramesByAck[ack] = stateFrame;
        return stateFrame;
    }

    private void SendReliable(int peerId, List<byte[]> frames)
    {
        foreach (byte[] frame in frames)
        {
            _transport.SendFrame(peerId, frame, true);
        }
    }

    private void PublishPings()
    {
        foreach (PeerPing ping in _transport.PeerPings())
        {
            if (!_peers.TryGetValue(ping.PeerId, out Peer? peer))
                continue;
            Entity player = _world[peer.Player];
            if (player.Exists)
                player.Set(new Ping(ping.PingMs));
        }
    }

    private bool TrySpendBudget(Peer peer, PlainKind kind)
    {
        ulong now = _clock();
        if (Registry.ChatLines.Contains(kind))
            return peer.Chat.Allow(now);
        if (!peer.Budgets.TryGetValue(kind, out RateBucket budget))
            budget = new RateBucket(CHAT_BURST, CHAT_PER_SECOND);
        bool isAllowed = budget.Allow(now);
        peer.Budgets[kind] = budget;
        return isAllowed;
    }

    private bool IsSignedByAdmin(Peer peer, CommandFrame command)
    {
        if (command.Signature is not { } signature)
            return false;
        Entity player = _world[peer.Player];
        if (player.Find<AdminKey>() is not { } key || player.Find<AdminSequence>() is not { } last)
            return false;
        if (signature.Sequence <= last.Last)
            return false;
        byte[] payload = CommandFrames.SignablePayload(command.Command);
        byte[] expected = AdminCrypto.ComputeCommandTag(key.Value.AsSpan(), peer.Player.Value, signature.Sequence,
            CommandFrames.ADMIN_ACTION, payload);
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(expected, signature.Tag))
                return false;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(expected);
        }

        player.Set(new AdminSequence(signature.Sequence));
        return true;
    }

    private void Refuse(PendingRefusal refusal)
    {
        Entity player = _world[refusal.Player];
        if (!player.Exists)
            return;
        Entity answer = _world.Spawn();
        answer.Set(new Transient());
        answer.Set(new CommandRefused(refusal.Seq, refusal.Reason));
        answer.Relate<Addressee>(player);
    }

    private sealed class Peer(EntityId player)
    {
        public EntityId Player { get; } = player;
        public int Ack { get; set; }
        public bool IsProjected { get; set; }
        public RateBucket Chat = new(CHAT_BURST, CHAT_PER_SECOND);
        public Dictionary<PlainKind, RateBucket> Budgets { get; } = [];
    }

    private sealed record PendingCommand(EntityId Player, uint Seq, ComponentValue Value);

    private sealed record PendingRefusal(EntityId Player, uint Seq, string Reason);
}
