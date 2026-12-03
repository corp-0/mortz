using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Logging;
using Mortz.Client.Match;
using Mortz.Client.Net;
using Mortz.Client.Session;
using Mortz.Core.Sim;
using Mortz.Extensions;
using Mortz.Net.Gns;
using Serilog;

namespace Mortz.Client.Diagnostics;

/// <summary>
/// </summary>
[Meta(typeof(IAutoNode))]
public partial class NetStatsProbe : Node
{
    private static readonly ILogger _log = MortzLog.For("stats");

    [Export] private GameView _gameView = null!;
    [Export] private LocalPlayerController _localPlayer = null!;

    [Dependency]
    private NetworkManager Network => this.DependOn<NetworkManager>();

    [Dependency]
    private ClientSession Session => this.DependOn<ClientSession>();

    public override void _Notification(int what) => this.Notify(what);

    private int _frames;
    private float _corrSum;
    private int _corrCount;
    private bool _isEnabled;

    public override void _Ready()
    {
        _isEnabled = CmdArgs.HasFlag("--net-stats");
        SetPhysicsProcess(_isEnabled);
    }

    public void OnResolved()
    {
        if (_isEnabled)
            this.Subscribe(() => Session.Corrected += OnCorrected, () => Session.Corrected -= OnCorrected);
    }

    private void OnCorrected(Vec2 correction)
    {
        _corrSum += correction.Length();
        _corrCount++;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (++_frames < SimConfig.TICK_RATE)
            return;
        _frames = 0;
        GnsRealTimeStatus status = Network.Status ?? default;
        int newest = Session.History.NewestTick;
        float interpTicks = newest - _gameView.RenderTick;
        float corrAvg = _corrCount > 0 ? _corrSum / _corrCount : 0;
        _log.Information(
            "unix={Unix:F3} seq={Seq} ack={Ack} newest={Newest} predicted={Predicted} renderTick={RenderTick:F1} " +
            "interp={Interp:F1}tk ping={Ping}ms corr={Correction:F2}px up={SentBytes:F0}B/{SentPackets:F0}pk " +
            "down={RecvBytes:F0}B/{RecvPackets:F0}pk",
            Time.GetUnixTimeFromSystem(), Session.NextSeq, Session.AckTick, newest, Session.PredictedTick,
            _gameView.RenderTick, interpTicks, status.PingMs, corrAvg, status.OutBytesPerSec,
            status.OutPacketsPerSec, status.InBytesPerSec, status.InPacketsPerSec);
        _corrSum = 0;
        _corrCount = 0;
    }
}
