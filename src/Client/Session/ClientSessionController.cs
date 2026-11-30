using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Admin;
using Mortz.Client.Hooks;
using Mortz.Client.Hosting;
using Mortz.Client.Logging;
using Mortz.Client.Match;
using Mortz.Client.Menus;
using Mortz.Client.Net;
using Mortz.Client.Servers;
using Mortz.Client.Settings;
using Mortz.Core.Terrain;
using Mortz.Protocol.Hosting;
using Mortz.Protocol.Net;
using Mortz.Protocol.Net.Admission;
using Mortz.Protocol.Net.Lobby;
using Mortz.Protocol.Net.Sim;
using Mortz.Protocol.Terrain;
using Serilog;
using CryptoRandom = System.Security.Cryptography.RandomNumberGenerator;

#if TOOLS
using Mortz.Client.E2E;
#endif

namespace Mortz.Client.Session;

/// <summary>Owns connection, session, lobby, and match-scene transitions for
/// one client.</summary>
[Meta(typeof(IAutoNode))]
public partial class ClientSessionController : Node, ISessionExit,
    IHandle<LobbyLoadMsg>,
    IHandle<LobbyWaitMsg>,
    IHandle<MatchLoadMsg>,
    IHandle<TerrainChunkMsg>,
    IProvide<ISessionExit>, IProvide<ServerBrowserController>
{
    private static readonly ILogger _log = MortzLog.For("client");

    private const int CONNECT_RETRIES = 5;
    private const ulong RELAY_WAIT_MS = 8_000;

    [Export] private PackedScene _gameViewScene = null!;
    [Export] private PackedScene _lobbyScene = null!;
    [Export] private PackedScene _sessionScene = null!;
    [Export] private PackedScene _menuScene = null!;

    private readonly ClientConnectionAttempt _connection = new(CONNECT_RETRIES);
    private readonly ClientSession _session = new();
    [Dependency] private ClientSettings Settings => this.DependOn<ClientSettings>();
    [Dependency] private IClientTicketProvider Tickets => this.DependOn<IClientTicketProvider>();
    [Dependency] private IInternetDiscovery Discovery => this.DependOn<IInternetDiscovery>();
    private ulong _knownRecipient;
    private bool _relayFailed;
    private bool _relayOnly;
    private ulong _relayDeadline;
    private int _joinGeneration;
    private ClientAdmission? _admission;
    private ServerBrowserController? _browser;
    private PendingMatchEntry? _pendingMatch;
    private ConnectedSession? _connectedSession;
    private Lobby? _lobby;
    private MainMenu? _menu;
    private string? _pendingLocalAdminPassword;
    private OwnedServerProcess? _localServer;
    private Task<HostControlMessage>? _localStartup;
    private Task? _localStop;
    private string _hostPlayerName = "";
    private bool _subscribed;

    [Dependency]
    private NetworkManager Network => this.DependOn<NetworkManager>();

    ISessionExit IProvide<ISessionExit>.Value() => this;
    ServerBrowserController IProvide<ServerBrowserController>.Value() => _browser!;

    public override void _Notification(int what)
    {
        this.Notify(what);
    }

    public void OnResolved()
    {
        _admission = new ClientAdmission(Tickets, Network, Time.GetTicksMsec);
        _admission.Accepted += OnAdmitted;
        _admission.Rejected += OnAdmissionRejected;
        GetTree().ProcessFrame += AdvanceSession;
        ServerProbe probe = new() { Name = "ServerProbe" };
        AddChild(probe);
        _browser = new ServerBrowserController(probe, () => Settings.Favorites, Settings.SetFavorites, Discovery, Time.GetTicksMsec);
        _browser.JoinRequested += OnBrowserJoinRequested;
        this.Provide();
        Subscribe();
        CreateMenu(autoStartIntro: false);
        string? autoConnect = CmdArgs.GetValue("--connect");
        if (autoConnect == null)
            return;
        string playerName = CmdArgs.GetValue("--name") ?? Settings.PlayerName;
        ulong steamId = ulong.TryParse(CmdArgs.GetValue("--steam-id"), out ulong id) ? id : 0;
        StartConnecting(autoConnect, CmdArgs.GetInt("--port", NetConfig.DEFAULT_PORT),
            playerName, steamId);
    }

    public void OnExitTree()
    {
        GetTree().ProcessFrame -= AdvanceSession;
        _admission?.Dispose();
        if (_browser != null)
        {
            _browser.JoinRequested -= OnBrowserJoinRequested;
            _browser.Dispose();
        }
        Unsubscribe();
        _connection.Cancel();
        StopLocalServer();
        try
        {
            _localStop?.GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            _log.Error(exception, "failed to stop local server");
        }
    }

    public void OnHostRequested(int port, string playerName, string adminPassword,
        string serverName, bool allowJoinInProgress = true)
    {
        if (_localStop is { IsCompleted: false })
        {
            _menu?.SetStatus("The previous local server is still stopping. Try again shortly.");
            return;
        }
        if (_localServer != null || !_session.TryBeginConnecting())
            return;
        _connection.Cancel();
        Network.ResetPeer();
        _browser?.Close();
        string localAdminPassword = adminPassword.Length > 0
            ? adminPassword
            : Convert.ToHexString(CryptoRandom.GetBytes(32));
        try
        {
            _localServer = new OwnedServerProcess();
            _localStartup = _localServer.StartAsync(ServerLauncher.CreateStartInfo(port,
                localAdminPassword, serverName, allowJoinInProgress));
            _pendingLocalAdminPassword = localAdminPassword;
            _hostPlayerName = playerName;
            _menu?.SetStatus("Starting local server...");
        }
        catch (Exception exception)
        {
            ReturnToMenu($"Failed to start local server: {exception.Message}", stopLocalServer: true);
        }
    }

    public void OnJoinRequested(string address, int port, string playerName)
    {
        if (_session.Stage is not (ClientSessionStage.MENU or ClientSessionStage.CONNECTING))
            return;
        StopLocalServer();
        _pendingLocalAdminPassword = null;
        StartConnecting(address, port, playerName);
    }

    private void OnBrowserJoinRequested(ServerJoinRequest request)
    {
        if (_session.Stage is not (ClientSessionStage.MENU or ClientSessionStage.CONNECTING))
            return;
        StopLocalServer();
        _pendingLocalAdminPassword = null;
        StartConnecting(request.Address, request.Port, Settings.PlayerName, request.KnownSteamAccountId,
            request.RelayOnly);
    }

    private void AdvanceLocalServer()
    {
        if (_localStop is { IsCompleted: true } stop)
        {
            _localStop = null;
            if (stop.IsFaulted)
            {
                _log.Error(stop.Exception, "failed to stop local server");
                _menu?.SetStatus("Failed to stop local server. See the log for details.");
            }
        }
        if (_localStartup is { IsCompleted: true } startup)
        {
            _localStartup = null;
            try
            {
                HostControlMessage ready = startup.GetAwaiter().GetResult();
                _log.Information("local server ready at {Address}:{Port}, query port {QueryPort}",
                    ready.Address, ready.GamePort, ready.QueryPort);
                StartConnecting(ready.Address, ready.GamePort, _hostPlayerName);
            }
            catch (Exception exception)
            {
                _log.Error(exception, "local server startup failed");
                ReturnToMenu(exception.Message, stopLocalServer: true);
            }
        }
        else if (_localStartup == null && _localServer?.HasExited == true)
            ReturnToMenu("Local server stopped unexpectedly.", stopLocalServer: true);
    }

    private void StopLocalServer()
    {
        if (_localServer == null)
            return;
        OwnedServerProcess server = _localServer;
        Task<HostControlMessage>? startup = _localStartup;
        _localServer = null;
        _localStartup = null;
        _localStop = FinishLocalServerAsync(server, startup);
    }

    private static async Task FinishLocalServerAsync(OwnedServerProcess server, Task<HostControlMessage>? startup)
    {
        await server.StopAsync().ConfigureAwait(false);
        if (startup != null)
        {
            try { await startup.ConfigureAwait(false); }
            catch (Exception) { /* A cancelled launch has no result to present. */ }
        }
    }

    private void CancelMenuConnection()
    {
        if (_session.Stage is ClientSessionStage.CONNECTING or ClientSessionStage.WAITING_FOR_LOBBY)
            ReturnToMenu("", stopLocalServer: true);
    }

    public void OnReadyToggled(bool ready) => new SetReadyMsg(ready).SendToServer(Network);

    public void LeaveSession(string reason) => ReturnToMenu(reason, stopLocalServer: true);

    private void Subscribe()
    {
        Network.OfferReceived += OnOffer;
        Network.AdmissionAcceptedReceived += OnAccepted;
        Network.AdmissionRejectedReceived += OnRejected;
        Network.TransportReset += OnTransportReset;
        Network.Connected += OnConnected;
        Network.ConnectionFailed += OnConnectionFailed;
        Network.Disconnected += OnDisconnected;
        Network.Router.Add(this);
        Network.SnapshotReceived += ReceiveSnapshot;
        _subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!_subscribed)
            return;
        Network.OfferReceived -= OnOffer;
        Network.AdmissionAcceptedReceived -= OnAccepted;
        Network.AdmissionRejectedReceived -= OnRejected;
        Network.TransportReset -= OnTransportReset;
        Network.Connected -= OnConnected;
        Network.ConnectionFailed -= OnConnectionFailed;
        Network.Disconnected -= OnDisconnected;
        Network.Router.Remove(this);
        Network.SnapshotReceived -= ReceiveSnapshot;
        _subscribed = false;
    }

    private void StartConnecting(string address, int port, string playerName, ulong knownRecipient = 0,
        bool relayOnly = false)
    {
        if (!_session.TryBeginConnecting())
            return;
        _knownRecipient = knownRecipient;
        _relayOnly = relayOnly && knownRecipient != 0;
        _relayFailed = false;
        _relayDeadline = Time.GetTicksMsec() + RELAY_WAIT_MS;
        _joinGeneration++;
        _browser?.Close();
        _connection.Start(address, port, playerName);
        _pendingMatch = null;
        _menu?.SetStatus($"Connecting to {address}:{port}...");
        _log.Information("connecting to {Address}:{Port}", address, port);
        TryConnect();
    }

    private void TryConnect()
    {
        if (!_relayFailed && _knownRecipient != 0 && Network.RelayStarting && Time.GetTicksMsec() < _relayDeadline)
        {
            int generation = _joinGeneration;
            GetTree().CreateTimer(0.25).Timeout += () =>
            {
                if (generation == _joinGeneration && _session.Stage == ClientSessionStage.CONNECTING)
                    TryConnect();
            };
            return;
        }
        Network.ResetPeer();
        Error error = Network.StartClient(_connection.Address, _connection.Port,
            _relayFailed ? 0 : _knownRecipient, _relayOnly);
        if (error != Error.Ok)
            OnConnectionFailed();
    }

    private void OnConnectionFailed()
    {
        // A FakeIP isn't a real address, so a relay-only join just retries the relay.
        if (Network.ViaRelay && !_relayFailed && !_relayOnly)
        {
            _relayFailed = true;
            _log.Information("Steam relay connection failed, trying {Address}:{Port} directly",
                _connection.Address, _connection.Port);
            TryConnect();
            return;
        }
        ConnectionFailure failure = _connection.Failed();
        if (failure.Action == ConnectionFailureAction.IGNORE)
            return;
        if (failure.Action == ConnectionFailureAction.RETRY)
        {
            _menu?.SetStatus($"Retrying... ({failure.RetryNumber}/{failure.MaxRetries})");
            GetTree().CreateTimer(1.0).Timeout += () =>
            {
                if (_connection.BeginScheduledRetry(failure.Generation))
                    TryConnect();
            };
            return;
        }

        _log.Information("connection failed");
        ReturnToMenu("Connection failed.", stopLocalServer: true);
    }

    private void OnConnected()
    {
        _connection.Connected();
        _log.Information("connected, peer id {PeerId}", Network.LocalPeerId);
        _menu?.SetStatus("Waiting for admission...");
        _admission!.Begin(_connection.PlayerName, (byte)Settings.HelmetStyle,
            (byte)Settings.BodyStyle, (byte)Settings.ArmorColor, Time.GetTicksMsec(), _knownRecipient);
    }

    private void OnOffer(AdmissionOffer offer)
    {
        _menu?.SetStatus(offer.Mode == AdmissionMode.STEAM ? "Verifying Steam account..." : "Joining as guest...");
        _admission?.Offer(offer, Time.GetTicksMsec());
    }

    private void OnAccepted(AdmissionAccepted accepted) => _admission?.Accept(accepted);
    private void OnRejected(AdmissionRejected rejected) => _admission?.Reject(rejected);
    private void OnTransportReset() => _admission?.Reset();

    private void OnAdmitted(AdmissionMode mode)
    {
        Network.MarkClientAdmitted();
        CreateConnectedSession();
        _menu?.SetStatus("Entering game...");
        _log.Information("admitted as {Mode}, peer id {PeerId}", mode, Network.LocalPeerId);
    }

    private void OnAdmissionRejected(AdmissionRejection reason)
    {
        _log.Information("admission rejected: {Reason}", reason);
        ReturnToMenu(AdmissionReasons.Describe(reason), stopLocalServer: true);
    }

    public void Handle(in LobbyWaitMsg message)
    {
        if (message.Generation < Network.Router.MatchGeneration)
        {
            return;
        }
        if (!_session.TryWaitForLobby())
        {
            return;
        }
        _pendingMatch = null;
        _connectedSession?.Connection.CloseMatch();
        Network.Router.MatchGeneration = message.Generation;
        DisposeLobby();
        CreateMenu(autoStartIntro: false);
        _menu!.ShowHome();
        _menu.SetStatus("Match ended. Waiting for the lobby...");
    }

    public void Handle(in LobbyLoadMsg message)
    {
        if (message.Generation < Network.Router.MatchGeneration)
            return;
        bool returningFromMatch = _session.Stage is
            ClientSessionStage.LOADING_MATCH or ClientSessionStage.PLAYING;
        if (!_session.TryEnterLobby())
            return;
        if (returningFromMatch)
        {
            _connectedSession?.Connection.CloseMatch();
            _pendingMatch = null;
        }
        Network.Router.MatchGeneration = message.Generation;
        DisposeMenu();
        CreateLobby(message.Generation);
    }

    public void Handle(in MatchLoadMsg message)
    {
        if (message.Generation < Network.Router.MatchGeneration)
            return;
        if (!_session.TryBeginMatchLoad())
            return;
        if (!PendingMatchEntry.TryCreate(message, out PendingMatchEntry? bootstrap,
                out string error))
        {
            RejectMatchLoad(error);
            return;
        }

        _log.Information("map '{Map}' verified", bootstrap!.Map.DisplayName);
        Network.Router.MatchGeneration = message.Generation;
        _pendingMatch = bootstrap;
    }

    public void Handle(in TerrainChunkMsg message)
    {
        if (_pendingMatch is not PendingMatchEntry pending)
            return;
        TerrainChunkResult result = pending.Terrain.Accept(message);
        if (result.State is TerrainChunkState.IGNORED or TerrainChunkState.WAITING)
            return;
        if (result.State == TerrainChunkState.REJECTED)
        {
            RejectMatchLoad(result.Error);
            return;
        }

        EnterMatch(pending, result.Data!);
    }

    private void EnterMatch(PendingMatchEntry entry, byte[] terrainData)
    {
        if (_connectedSession == null || !_session.TryEnterMatch())
            return;
#if TOOLS
        if (E2ELaunch.ScreenLoadDelayMs > 0)
        {
            DelayMatchEntry(entry, terrainData);
            return;
        }
#endif
        MountMatch(entry, terrainData);
    }

#if TOOLS
    private void DelayMatchEntry(PendingMatchEntry entry, byte[] terrainData)
    {
        GetTree().CreateTimer(E2ELaunch.ScreenLoadDelayMs / 1000.0).Timeout += () =>
        {
            if (IsInstanceValid(this) && IsInsideTree() && _pendingMatch == entry && _connectedSession != null)
                MountMatch(entry, terrainData);
        };
    }
#endif

    private void MountMatch(PendingMatchEntry entry, byte[] terrainData)
    {
        if (_connectedSession is not ConnectedSession connectedSession)
            return;
        TerrainMask mask = entry.Map.BuildMask();
        try
        {
            TerrainSync.Apply(mask, entry.Terrain.Encoding, terrainData);
        }
        catch (IOException exception)
        {
            RejectMatchLoad($"Invalid terrain sync: {exception.Message}");
            return;
        }
        ClientConnectionScope connection = connectedSession.Connection;
        ClientMatchRuntime runtime = connection.OpenMatch(entry.Generation, entry.Participation,
            mask, entry.Terrain.Config, entry.Map.Zones, Network.LocalPeerId,
            Network.SendInputs, Time.GetTicksMsec);
        if (!runtime.InitializeSnapshot(entry.InitialSnapshot, entry.InitialSnapshotAck))
        {
            RejectMatchLoad("Invalid initial match snapshot.");
            return;
        }
        GameView gameView = _gameViewScene.Instantiate<GameView>();
        try
        {
            gameView.Initialize(connection.Features.Child!, entry.Map);
        }
        catch (IOException exception)
        {
            connection.CloseMatch();
            gameView.Free();
            RejectMatchLoad($"Invalid terrain sync: {exception.Message}");
            return;
        }

        // Joining straight into a running match never passes through the lobby,
        // so this is the only place that unmounts the menu on that path.
        DisposeMenu();
        DisposeLobby();

        connectedSession.AddChild(gameView);
        // Runs before the match features are disposed.
        connection.OwnMatch(() =>
        {
            if (IsInstanceValid(gameView))
                Detach(gameView);
        });
        _pendingMatch = null;
        new PhaseReadyMsg(entry.Generation).SendToServer(Network);
    }

    private void ReceiveSnapshot(byte[] data, int ack) =>
        _connectedSession?.Connection.Features.Child?.Feature<ClientMatchRuntime>()
            .AcceptSnapshot(data, ack);

    public override void _PhysicsProcess(double delta) =>
        _connectedSession?.Connection?.Features.Raise<IClientTick>(feature => feature.Tick());

    // Connection work must continue while gameplay processing is paused.
    private void AdvanceSession()
    {
        _admission?.Advance(Time.GetTicksMsec());
        _browser?.Advance();
        AdvanceLocalServer();
    }

    public override void _Process(double delta) =>
        _connectedSession?.Connection.Features.Raise<IClientFrame>(feature => feature.Frame((float)delta));

    private void RejectMatchLoad(string reason)
    {
        _log.Error("{Reason} Disconnecting.", reason);
        ReturnToMenu(reason, stopLocalServer: true);
    }

    private void OnDisconnected()
    {
        _log.Information("disconnected from server");
        ReturnToMenu("Disconnected.", stopLocalServer: true);
    }

    // Drops the peer itself: reaching the menu with a live connection would
    // leave the player in the server's roster with no way back to the session.
    private void ReturnToMenu(string status, bool stopLocalServer)
    {
        _connection.Cancel();
        Network.ResetPeer();
        _connectedSession?.Connection.CloseMatch();
        DisposeLobby();
        DisposeConnectedSession();
        _pendingMatch = null;
        _pendingLocalAdminPassword = null;
        _session.ReturnToMenu();
        CreateMenu(autoStartIntro: true);
        _menu!.ShowHome();
        _menu.SetStatus(status);
        if (stopLocalServer)
            StopLocalServer();
    }

    private void CreateMenu(bool autoStartIntro)
    {
        if (_menu != null)
            return;
        _menu = _menuScene.Instantiate<MainMenu>();
        _menu.HostRequested += OnHostRequested;
        _menu.NavigationRequested += CancelMenuConnection;
        AddChild(_menu);
        if (autoStartIntro)
            _menu.AutoStartIntro();
    }

    private void DisposeMenu()
    {
        Detach(_menu);
        _menu = null;
    }

    private void CreateConnectedSession()
    {
        if (_connectedSession != null)
            return;
        _connectedSession = _sessionScene.Instantiate<ConnectedSession>();
        AddChild(_connectedSession);
    }

    private void DisposeConnectedSession()
    {
        Detach(_connectedSession);
        _connectedSession = null;
    }

    private void CreateLobby(int generation)
    {
        if (_lobby != null || _connectedSession == null)
            return;
#if TOOLS
        if (E2ELaunch.ScreenLoadDelayMs > 0)
        {
            DelayLobbyEntry(generation);
            return;
        }
#endif
        MountLobby(generation);
    }

#if TOOLS
    private void DelayLobbyEntry(int generation)
    {
        ConnectedSession? connection = _connectedSession;
        GetTree().CreateTimer(E2ELaunch.ScreenLoadDelayMs / 1000.0).Timeout += () =>
        {
            if (IsInstanceValid(this) && IsInsideTree() && _lobby == null && connection != null &&
                ReferenceEquals(connection, _connectedSession) && _session.Stage == ClientSessionStage.LOBBY)
            {
                MountLobby(generation);
            }
        };
    }
#endif

    private void MountLobby(int generation)
    {
        if (_connectedSession is not ConnectedSession connectedSession)
            return;
        _lobby = _lobbyScene.Instantiate<Lobby>();
        _lobby.Initialize(generation);
        _lobby.ReadyToggled += OnReadyToggled;
        connectedSession.AddChild(_lobby);
        if (_pendingLocalAdminPassword is string password)
        {
            _pendingLocalAdminPassword = null;
            connectedSession.Connection.Features.Feature<ClientAdmin>().BeginAuthentication(password);
        }
    }

    private void DisposeLobby()
    {
        Detach(_lobby);
        _lobby = null;
    }

    // QueueFree alone defers the exit to end of frame, so a dying screen's
    // handlers would stay routed alongside the next screen's. Detaching first
    // unroutes them right away.
    private static void Detach(Node? node)
    {
        if (node == null)
            return;
        node.GetParent()?.RemoveChild(node);
        node.QueueFree();
    }
}
