#if TOOLS
using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Match;

namespace Mortz.Client.E2E;

[Meta(typeof(IAutoNode))]
public partial class E2EMatchProbe : Node
{
    private GameView _gameView = null!;
    private LocalPlayerController _localPlayer = null!;
    private bool _isAttached;

    [Dependency]
    private IE2EClientBridge Bridge => this.DependOn<IE2EClientBridge>();

    public override void _Notification(int what) => this.Notify(what);

    /// <summary>Must be called right after instantiating, before entering the tree.</summary>
    public void Initialize(GameView gameView, LocalPlayerController localPlayer)
    {
        _gameView = gameView;
        _localPlayer = localPlayer;
    }

    public void OnResolved()
    {
        _isAttached = true;
        Bridge.AttachMatch(_gameView, _localPlayer);
    }

    public void OnExitTree()
    {
        if (!_isAttached)
            return;
        _isAttached = false;
        Bridge.DetachMatch();
    }
}
#endif
