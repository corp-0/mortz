using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Chat;
using Mortz.Client.Console;
using Mortz.Client.Content;
using Mortz.Client.Net;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Client.Session;

[Meta(typeof(IAutoNode))]
public partial class ConnectedSession : Node, IProvide<ClientSession>, IProvide<ContentMapSource>, IProvide<SessionChat>,
    IProvide<SessionConsole>
{
    private int _player;

    [Dependency] private NetworkManager Network => this.DependOn<NetworkManager>();

    [Dependency] private ISessionExit Exit => this.DependOn<ISessionExit>();

    private SessionChat _chat = null!;

    private SessionConsole _console = null!;

    SessionChat IProvide<SessionChat>.Value() => _chat;

    SessionConsole IProvide<SessionConsole>.Value() => _console;

    ClientSession IProvide<ClientSession>.Value() => Session;
    ContentMapSource IProvide<ContentMapSource>.Value() => Maps;

    public ClientSession Session { get; private set; } = null!;

    public ContentMapSource Maps { get; } = new();

    public Func<PlayerInput>? SampleInput { get; set; }

    public event Action<Dirty>? WorldChanged;

    public event Action<string>? Failed;

    public override void _Notification(int what) => this.Notify(what);

    public void Initialize(int player) => _player = player;

    public void OnResolved()
    {
        Session = new ClientSession(Network, Maps);
        Session.Admit(_player);
        _chat = new SessionChat(Session);
        _console = new SessionConsole(Session, Exit);
        Session.WorldChanged += OnWorldChanged;
        Network.WorldFrameReceived += Receive;
        this.Provide();
        AttachE2E();
    }

    partial void AttachE2E();

    partial void DetachE2E();

    public void OnExitTree()
    {
        DetachE2E();
        Network.WorldFrameReceived -= Receive;
        Session.WorldChanged -= OnWorldChanged;
        _chat.Dispose();
        _console.Dispose();
        Session.Dispose();
    }

    public override void _PhysicsProcess(double delta) => Session.Tick(SampleInput?.Invoke() ?? default);

    private void Receive(byte[] frame)
    {
        try
        {
            Session.Receive(frame);
        }
        catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException
                                              or EndOfStreamException)
        {
            Failed?.Invoke(exception.Message);
        }
    }

    private void OnWorldChanged(Dirty changed) => WorldChanged?.Invoke(changed);
}
