using System.Net;
using System.Text;
using System.Text.Json;
using Mortz.Client.Session;
using Mortz.Content;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Terrain;
using Mortz.Protocol.Input;
using Mortz.Protocol.Net;
using Mortz.Protocol.Net.Admission;
using Mortz.Protocol.Net.Stats;
using Mortz.Runtime.Tests.Core;
using Mortz.Runtime.Tests.Server;
using Mortz.Server;
using Mortz.Server.Admission;
using Mortz.Server.Host;
using Serilog.Core;

namespace Mortz.Runtime.Tests.Ecs;

internal sealed class LoopbackRig : IDisposable
{
    public const string PASSWORD = "rig admin password";

    private readonly List<Flight> _up = [];
    private readonly List<Flight> _down = [];
    private readonly Dictionary<int, RigClient> _clients = [];
    private readonly ServerAdmission _admission;
    private readonly Random _random = new(7);
    private int _nextPeer = 2;

    public LoopbackRig(MatchConfig? rules = null)
    {
        Maps.Add(Map);
        ServerBoot boot = new()
        {
            Map = Map,
            Rules = rules ?? TestWorlds.NoSpawnProtectionConfig,
            Catalog = EmptyCatalog,
            AdminPassword = PASSWORD,
            Name = "rig",
            GamePort = 7777,
            QueryPort = 7778,
            Seed = 1,
            NetStats = false,
            AllowJoinInProgress = true,
            VictoryLapTicks = SimConfig.TICK_RATE,
            Cheats = true,
        };
        HostLink link = new(this);
        Host = new ServerHost(boot, link, Maps, new MemoryScenarioStore(), Logger.None, () => NowMs, "rig");
        _admission = new ServerAdmission(new GuestAdmissionVerifier(), link, () => NowMs)
        {
            AssignPlayer = Host.Admit,
        };
        _admission.Departed += Host.Depart;
    }

    public static ContentCatalog EmptyCatalog { get; } = LoadEmptyCatalog();

    public static MapSnapshot Map { get; } = new()
    {
        MapId = "rig",
        DisplayName = "Rig",
        Hash = "rig-hash",
        Width = TestWorlds.WIDTH,
        Height = TestWorlds.HEIGHT,
        SpawnPoints =
        [
            new SpawnPoint(new Vec2(100, TestWorlds.FLOOR_Y)),
            new SpawnPoint(new Vec2(300, TestWorlds.FLOOR_Y)),
            new SpawnPoint(new Vec2(200, TestWorlds.FLOOR_Y)),
        ],
        InitialTerrain = new TerrainMask(TestWorlds.WIDTH, TestWorlds.HEIGHT,
            solid: (x, y) => x < TestWorlds.WALL_LEFT || x >= TestWorlds.WALL_RIGHT || y >= TestWorlds.HEIGHT - 8,
            destructible: (_, y) => y >= TestWorlds.FLOOR_Y),
    };

    public FakeMapSource Maps { get; } = new();

    public ServerHost Host { get; }

    public World ServerWorld => Host.World;

    public int Tick { get; private set; }

    public int UpDelay { get; set; } = 1;

    public int DownDelay { get; set; } = 1;

    public double StateLoss { get; set; }

    public int StateJitter { get; set; }

    public ulong NowMs => (ulong)(Tick * 1000L / SimConfig.TICK_RATE);

    public Action<RigClient>? BeforeDelivery { get; set; }

    public Action<RigClient>? AfterDelivery { get; set; }

    public RigClient Join(string name)
    {
        int peerId = _nextPeer++;
        RigClient client = new(this, peerId);
        _clients[peerId] = client;
        _admission.Connected(peerId, NowMs);
        client.Admission.Begin(name, default, NowMs);
        for (int i = 0; i < 20 && !client.Session.IsProjected; i++)
        {
            Step();
        }

        if (!client.Session.IsProjected)
            throw new InvalidOperationException($"{name} never got a projection.");
        return client;
    }

    public void Leave(RigClient client)
    {
        _clients.Remove(client.PeerId);
        _admission.Disconnected(client.PeerId);
    }

    public void Step()
    {
        Tick++;
        Deliver(_up, flight => ReceiveOnHost(flight.Peer, flight.Frame));
        Host.Step();
        foreach (RigClient client in _clients.Values)
        {
            BeforeDelivery?.Invoke(client);
        }

        Deliver(_down, flight =>
        {
            if (_clients.TryGetValue(flight.Peer, out RigClient? client))
                client.ReceiveFromHost(flight.Frame);
        });
        foreach (RigClient client in _clients.Values)
        {
            AfterDelivery?.Invoke(client);
            if (client.IsFrozen)
                continue;
            client.Session.Tick(client.Input);
            client.Ticks++;
            if (client.IsFreezing && client.Ticks % NetConfig.TICKS_PER_INPUT_PACKET == 0)
                client.IsFrozen = true;
        }
    }

    public void Freeze()
    {
        foreach (RigClient client in _clients.Values)
        {
            client.IsFreezing = true;
            if (client.Ticks % NetConfig.TICKS_PER_INPUT_PACKET == 0)
                client.IsFrozen = true;
        }
    }

    public Entity StartMatch()
    {
        foreach (RigClient client in _clients.Values)
        {
            client.Session.Send(new SetReady(true));
        }

        Entity? match = null;
        for (int i = 0; i < 30 && match is null; i++)
        {
            Step();
            match = ServerWorld.FindSingle<MatchPhase>()?.Entity;
        }

        Step(DownDelay + 2);
        foreach (RigClient client in _clients.Values)
        {
            client.Session.Send(new Loaded(match!.Value.Id));
        }

        for (int i = 0; i < 30; i++)
        {
            Step();
            if (match!.Value.Get<MatchPhase>().Kind == MatchPhaseKind.PLAYING)
                break;
        }

        Step(UpDelay + DownDelay + 2);
        return match!.Value;
    }

    public void Step(int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            Step();
        }
    }

    public void Settle(int ticks = 60)
    {
        double loss = StateLoss;
        int jitter = StateJitter;
        StateLoss = 0;
        StateJitter = 0;
        Step(ticks);
        StateLoss = loss;
        StateJitter = jitter;
    }

    public void Drain()
    {
        foreach (Flight flight in _down.OrderBy(flight => flight.Due).ToList())
        {
            if (_clients.TryGetValue(flight.Peer, out RigClient? client))
                client.ReceiveFromHost(flight.Frame);
        }

        _down.Clear();
    }

    public static string DumpReplicated(World world)
    {
        StringBuilder dump = new();
        foreach (Entity entity in world.Entities())
        {
            if (!IsReplicated(entity))
                continue;
            dump.AppendLine(entity.ToString());
            foreach (PlainKind kind in Registry.Components)
            {
                if (kind.To != To.BOTH || kind.Read(entity) is not { } value)
                    continue;
                dump.AppendLine($"  {JsonSerializer.Serialize(value, WorldDump.Options)}");
            }

            foreach (RelationKind kind in Registry.Relations)
            {
                if (kind.To != To.BOTH)
                    continue;
                List<Entity> targets = [.. kind.Targets(entity).Where(IsReplicated)];
                if (targets.Count > 0)
                    dump.AppendLine($"  {kind.Name} -> {string.Join(" ", targets)}");
            }
        }

        return dump.ToString();
    }

    private static ContentCatalog LoadEmptyCatalog()
    {
        string root = Path.Combine(Path.GetTempPath(), "mortz-empty-catalog");
        Directory.CreateDirectory(root);
        return ContentCatalog.Load(root).Catalog ??
               throw new InvalidOperationException("empty content root did not produce a catalog");
    }

    public void Dispose()
    {
        foreach (RigClient client in _clients.Values)
        {
            client.Session.Dispose();
        }

        Host.Dispose();
    }

    private static bool IsReplicated(Entity entity)
    {
        if (entity.Id.Value < 0)
            return false;
        foreach (PlainKind kind in Registry.Components)
        {
            if (kind.To == To.BOTH && kind.IsOn(entity))
                return true;
        }

        return false;
    }

    private void Send(List<Flight> lane, int peer, byte[] frame, bool isReliable, int delay)
    {
        if (!isReliable && lane == _down && _random.NextDouble() < StateLoss)
            return;
        int extra = !isReliable && StateJitter > 0 ? _random.Next(StateJitter + 1) : 0;
        lane.Add(new Flight(Tick + delay + extra, peer, frame));
    }

    private void Deliver(List<Flight> lane, Action<Flight> receive)
    {
        List<Flight> due = [.. lane.Where(flight => flight.Due <= Tick)];
        lane.RemoveAll(flight => flight.Due <= Tick);
        foreach (Flight flight in due)
        {
            receive(flight);
        }
    }

    private void ReceiveOnHost(int peer, byte[] frame)
    {
        switch (WireFrame.KindOf(frame))
        {
            case WireKind.ADMISSION:
                if (AdmissionWire.DecodeFromClient(frame) is AdmissionHello hello)
                    _admission.Hello(peer, hello, NowMs);
                break;
            case WireKind.COMMAND:
                Host.Command(peer, frame);
                break;
            case WireKind.INPUTS:
                if (WireFrame.TryReadInputs(frame, InputPacket.MAX_PACKET_BYTES, out byte[] packet))
                    Host.Inputs(peer, packet);
                break;
        }
    }

    private sealed record Flight(int Due, int Peer, byte[] Frame);

    private sealed class HostLink(LoopbackRig rig) : IHostTransport, IServerAdmissionTransport
    {
        public void SendFrame(int peerId, byte[] frame, bool isReliable) =>
            rig.Send(rig._down, peerId, frame, isReliable, rig.DownDelay);

        public void Disconnect(int peerId, string reason) => rig._clients.Remove(peerId);

        public PeerPing[] PeerPings() => [];

        public IPAddress? FindRemoteAddress(int peerId) => null;

        public WireStats PopWireStats() => default;

        public void Offer(int peerId, AdmissionOffer offer) =>
            rig.Send(rig._down, peerId, AdmissionWire.Encode(offer), true, rig.DownDelay);

        public void Accept(int peerId, AdmissionAccepted accepted) =>
            rig.Send(rig._down, peerId, AdmissionWire.Encode(accepted), true, rig.DownDelay);

        public void Reject(int peerId, AdmissionRejected rejected) =>
            rig.Send(rig._down, peerId, AdmissionWire.Encode(rejected), true, rig.DownDelay);
    }

    internal sealed class RigClient : IClientLink, IClientAdmissionTransport
    {
        private readonly LoopbackRig _rig;

        public RigClient(LoopbackRig rig, int peerId)
        {
            _rig = rig;
            PeerId = peerId;
            Session = new ClientSession(this, rig.Maps);
            Admission = new ClientAdmission(new GuestTicketProvider(), this, () => rig.NowMs);
            Admission.Accepted += _ => Session.Admit(Admission.AcceptedPlayer);
        }

        public int PeerId { get; }

        public ClientSession Session { get; }

        public ClientAdmission Admission { get; }

        public PlayerInput Input { get; set; }

        public int Ticks { get; set; }

        public bool IsFreezing { get; set; }

        public bool IsFrozen { get; set; }

        public Entity Player => Session.Player ?? throw new InvalidOperationException("Not admitted.");

        public Entity ServerPlayer => _rig.ServerWorld[Player.Id];

        public Entity? FindBody() => Player.Body;

        public void Send(byte[] frame, bool isReliable) =>
            _rig.Send(_rig._up, PeerId, frame, isReliable, _rig.UpDelay);

        public void Hello(AdmissionHello hello) =>
            _rig.Send(_rig._up, PeerId, AdmissionWire.Encode(hello), true, _rig.UpDelay);

        public void Proof(SteamProof proof) =>
            _rig.Send(_rig._up, PeerId, AdmissionWire.Encode(proof), true, _rig.UpDelay);

        public void ReceiveFromHost(byte[] frame)
        {
            switch (AdmissionWire.DecodeFromServer(frame))
            {
                case AdmissionOffer offer:
                    Admission.Offer(offer, _rig.NowMs);
                    return;
                case AdmissionAccepted accepted:
                    Admission.Accept(accepted);
                    return;
                case AdmissionRejected rejected:
                    Admission.Reject(rejected);
                    return;
            }

            Session.Receive(frame);
        }
    }
}
