using System.Net.Sockets;
using Godot;
using Mortz.Client.Logging;
using Mortz.Client.Session;
using Mortz.Net.Gns;
using Mortz.Protocol.Net;
using Mortz.Protocol.Net.Admission;
using Serilog;

namespace Mortz.Client.Net;

/// <summary>The client's connection to a server. GnsServerTransport is the server side.</summary>
[GlobalClass]
public partial class NetworkManager : Node, IClientLink, IClientAdmissionTransport, IGnsHandler
{
    private static readonly ILogger _log = MortzLog.For("net");

    private const GnsSend RELIABLE = GnsSend.RELIABLE | GnsSend.NO_NAGLE;
    private const GnsSend UNRELIABLE = GnsSend.UNRELIABLE | GnsSend.NO_NAGLE;
    // Inputs are re-sent redundantly, so a stale one is worth less than a dropped one.
    private const GnsSend INPUTS = GnsSend.UNRELIABLE | GnsSend.NO_NAGLE | GnsSend.NO_DELAY;

    public event Action<AdmissionOffer>? OfferReceived;
    public event Action<AdmissionAccepted>? AdmissionAcceptedReceived;
    public event Action<AdmissionRejected>? AdmissionRejectedReceived;
    public bool ClientAdmitted { get; private set; }

    public int AcceptedPlayer { get; private set; }

    /// <summary>Fires once the server assigns <see cref="LocalPeerId"/>.</summary>
    public event Action? Connected;
    public event Action? ConnectionFailed;
    public event Action? Disconnected;
    public event Action? TransportReset;
    public event Action<byte[]>? WorldFrameReceived;

    private GnsClient? _client;

    /// <summary>0 means no session.</summary>
    public int LocalPeerId { get; private set; }

    /// <summary>Steam's client networking when Steam runs, for joins over Steam Datagram Relay.</summary>
    public GnsLibrary? Relay { get; set; }

    /// <summary>Whether the latest <see cref="StartClient"/> went through Steam's relays.</summary>
    public bool ViaRelay { get; private set; }

    private bool RelayReady => Relay is { AuthenticationReady: true, RelayNetworkReady: true };

    /// <summary>Steam runs but its relays aren't usable yet.</summary>
    public bool RelayStarting => Relay != null && !RelayReady;

    /// <summary>Ping and per-second traffic, null without a connection.</summary>
    public GnsRealTimeStatus? Status => _client?.Status(_client.Connection);

    public override void _ExitTree() => Close();

    public override void _Process(double delta) => _client?.Pump(this);

    /// <summary>Goes through Steam's relays when <paramref name="relaySteamId"/> names the
    /// server and the relays are ready, otherwise straight to the address.</summary>
    public Error StartClient(string address, int port, ulong relaySteamId = 0, bool relayOnly = false)
    {
        ViaRelay = relaySteamId != 0 && RelayReady;
        if (relayOnly && !ViaRelay)
        {
            _log.Warning("Steam relay isn't ready, can't reach {SteamId}", relaySteamId);
            return Error.CantConnect;
        }
        if (ViaRelay)
        {
            try
            {
                _client = GnsClient.ConnectP2P(Relay!, relaySteamId, 0);
                _log.Information("connecting to {SteamId} through Steam relay", relaySteamId);
                return Error.Ok;
            }
            catch (GnsException e)
            {
                _log.Warning("could not start a relay connection: {Reason}", e.Message);
                return Error.CantConnect;
            }
        }
        if (GnsRuntime.Load() is not { } lib)
            return Error.CantCreate;
        try
        {
            _client = GnsClient.Connect(lib, address, port);
            return Error.Ok;
        }
        catch (Exception e) when (e is GnsException or SocketException)
        {
            _log.Warning("could not connect to {Address}:{Port}: {Reason}", address, port, e.Message);
            return Error.CantConnect;
        }
    }

    public void ResetPeer()
    {
        Close();
        TransportReset?.Invoke();
    }

    private void Close()
    {
        ClientAdmitted = false;
        AcceptedPlayer = 0;
        _client?.Dispose();
        _client = null;
        LocalPeerId = 0;
    }

    public void MarkClientAdmitted() => ClientAdmitted = true;

    void IGnsHandler.OnConnected(uint connection) { }

    void IGnsHandler.OnDisconnected(uint connection, bool wasConnected, int reason, string debug)
    {
        bool hadSession = LocalPeerId != 0;
        _log.Information("connection closed ({Reason} {Debug})", reason, debug);
        _client?.Dispose();
        _client = null;
        if (hadSession)
            Disconnected?.Invoke();
        else
            ConnectionFailed?.Invoke();
    }

    void IGnsHandler.OnMessage(uint connection, ReadOnlySpan<byte> frame)
    {
        switch (WireFrame.KindOf(frame))
        {
            case WireKind.ADMISSION:
                Admission(AdmissionWire.DecodeFromServer(frame));
                break;
            case WireKind.DELTA or WireKind.DELTA_PART or WireKind.STATE when ClientAdmitted:
                WorldFrameReceived?.Invoke([.. frame]);
                break;
        }
    }

    private void Admission(object? message)
    {
        switch (message)
        {
            case PeerAssigned assigned when LocalPeerId == 0 && assigned.PeerId > NetConfig.SERVER_PEER_ID:
                LocalPeerId = assigned.PeerId;
                Connected?.Invoke();
                break;
            case AdmissionOffer offer:
                OfferReceived?.Invoke(offer);
                break;
            case AdmissionAccepted accepted:
                AcceptedPlayer = accepted.Player;
                AdmissionAcceptedReceived?.Invoke(accepted);
                break;
            case AdmissionRejected rejected:
                ClientAdmitted = false;
                AdmissionRejectedReceived?.Invoke(rejected);
                break;
        }
    }

    void IClientAdmissionTransport.Hello(AdmissionHello hello) =>
        _client?.Send(AdmissionWire.Encode(hello), RELIABLE);

    void IClientAdmissionTransport.Proof(SteamProof proof) =>
        _client?.Send(AdmissionWire.Encode(proof), RELIABLE);

    void IClientLink.Send(byte[] frame, bool isReliable)
    {
        if (!ClientAdmitted)
            return;
        GnsSend flags = RELIABLE;
        if (!isReliable)
            flags = WireFrame.KindOf(frame) == WireKind.INPUTS ? INPUTS : UNRELIABLE;
        _client?.Send(frame, flags);
    }
}
