using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Hosting;
using Mortz.Client.Logging;
using Mortz.Client.Match;
using Mortz.Client.Menus;
using Mortz.Client.Net;
using Mortz.Client.Servers;
using Mortz.Client.Settings;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Protocol.Hosting;
using Mortz.Protocol.Net;
using Mortz.Protocol.Net.Admission;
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
    private readonly SessionLifecycle _session = new();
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
    private ConnectedSession? _connectedSession;
    private GameView? _gameView;
    private EntityId? _gameViewMatch;
    private EntityId? _loadedMatch;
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

    public void OnReadyToggled(bool ready) => _connectedSession?.Session.Send(new SetReady(ready));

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
        _admission!.Begin(_connection.PlayerName, Settings.Appearance, Time.GetTicksMsec(), _knownRecipient);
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
        CreateConnectedSession(_admission!.AcceptedPlayer);
        _menu?.SetStatus("Entering game...");
        _log.Information("admitted as {Mode}, peer id {PeerId}", mode, Network.LocalPeerId);
    }

    private void OnAdmissionRejected(AdmissionRejection reason)
    {
        _log.Information("admission rejected: {Reason}", reason);
        ReturnToMenu(AdmissionReasons.Describe(reason), stopLocalServer: true);
    }

    private void OnWorldChanged(Dirty changed) => PresentScreen();

    private void PresentScreen()
    {
        if (_connectedSession is not { } connected || connected.Session.Player is not { } player)
            return;
        World world = connected.Session.World;
        if (world.FindSingle<MatchPhase>() is not (Entity match, _))
        {
            UnmountMatch();
            EnterLobby();
            return;
        }

        if (_gameView is not null && _gameViewMatch == match.Id)
        {
            ReportLoaded(connected, player, match);
            return;
        }

        UnmountMatch();
        bool isSeated = player.Body is not null;
        if (!player.Has<Loading>() && !isSeated && !player.Has<Spectator>())
        {
            WaitForLobby();
            return;
        }

        if (!_session.TryBeginMatchLoad() || !_session.TryEnterMatch())
            return;
#if TOOLS
        if (E2ELaunch.ScreenLoadDelayMs > 0)
        {
            DelayMatchEntry(match.Id);
            return;
        }
#endif
        MountMatch(match);
    }

    private void WaitForLobby()
    {
        if (!_session.TryWaitForLobby())
            return;
        DisposeLobby();
        CreateMenu(autoStartIntro: false);
        _menu!.ShowHome();
        _menu.SetStatus("Match ended. Waiting for the lobby...");
    }

    private void EnterLobby()
    {
        if (_lobby is not null)
            return;
        if (!_session.TryEnterLobby())
            return;
        DisposeMenu();
        CreateLobby();
    }

#if TOOLS
    private void DelayMatchEntry(EntityId matchId)
    {
        GetTree().CreateTimer(E2ELaunch.ScreenLoadDelayMs / 1000.0).Timeout += () =>
        {
            if (!IsInstanceValid(this) || !IsInsideTree() || _connectedSession is not { } connected)
                return;
            if (connected.Session.World.FindSingle<MatchPhase>() is (Entity match, _) && match.Id == matchId &&
                _gameView is null)
                MountMatch(match);
        };
    }
#endif

    private void MountMatch(Entity match)
    {
        if (_connectedSession is not ConnectedSession connected)
            return;
        MapChoice choice = match.Get<MapChoice>();
        if (connected.Maps.FindPackage(choice.Id) is not { } map || map.Hash != choice.Hash)
        {
            RejectMatchLoad($"Map mismatch: {choice.Id}");
            return;
        }

        _log.Information("map '{Map}' verified", map.DisplayName);
        GameView gameView = _gameViewScene.Instantiate<GameView>();
        gameView.Initialize(connected, map);
        // Joining straight into a running match never passes through the lobby,
        // so this is the only place that unmounts the menu on that path.
        DisposeMenu();
        DisposeLobby();
        connected.AddChild(gameView);
        _gameView = gameView;
        _gameViewMatch = match.Id;
        if (connected.Session.Player is { } player)
            ReportLoaded(connected, player, match);
    }

    private void ReportLoaded(ConnectedSession connected, Entity player, Entity match)
    {
        if (!player.Has<Loading>() || _loadedMatch == match.Id)
            return;
        _loadedMatch = match.Id;
        connected.Session.Send(new Loaded(match.Id));
    }

    private void UnmountMatch()
    {
        if (_gameView is null)
            return;
        Detach(_gameView);
        _gameView = null;
        _gameViewMatch = null;
        _loadedMatch = null;
    }

    // Connection work must continue while gameplay processing is paused.
    private void AdvanceSession()
    {
        _admission?.Advance(Time.GetTicksMsec());
        _browser?.Advance();
        AdvanceLocalServer();
    }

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
        UnmountMatch();
        DisposeLobby();
        DisposeConnectedSession();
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

    private void CreateConnectedSession(int player)
    {
        if (_connectedSession != null)
            return;
        _connectedSession = _sessionScene.Instantiate<ConnectedSession>();
        _connectedSession.Initialize(player);
        _connectedSession.WorldChanged += OnWorldChanged;
        _connectedSession.Failed += RejectMatchLoad;
        AddChild(_connectedSession);
    }

    private void DisposeConnectedSession()
    {
        if (_connectedSession is not null)
        {
            _connectedSession.WorldChanged -= OnWorldChanged;
            _connectedSession.Failed -= RejectMatchLoad;
        }
        Detach(_connectedSession);
        _connectedSession = null;
    }

    private void CreateLobby()
    {
        if (_lobby != null || _connectedSession == null)
            return;
#if TOOLS
        if (E2ELaunch.ScreenLoadDelayMs > 0)
        {
            DelayLobbyEntry();
            return;
        }
#endif
        MountLobby();
    }

#if TOOLS
    private void DelayLobbyEntry()
    {
        ConnectedSession? connection = _connectedSession;
        GetTree().CreateTimer(E2ELaunch.ScreenLoadDelayMs / 1000.0).Timeout += () =>
        {
            if (IsInstanceValid(this) && IsInsideTree() && _lobby == null && connection != null &&
                ReferenceEquals(connection, _connectedSession) && _session.Stage == ClientSessionStage.LOBBY)
            {
                MountLobby();
            }
        };
    }
#endif

    private void MountLobby()
    {
        if (_connectedSession is not ConnectedSession connectedSession)
            return;
        _lobby = _lobbyScene.Instantiate<Lobby>();
        _lobby.ReadyToggled += OnReadyToggled;
        connectedSession.AddChild(_lobby);
        if (_pendingLocalAdminPassword is string password)
        {
            _pendingLocalAdminPassword = null;
            connectedSession.Session.ClaimAdmin(password);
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
