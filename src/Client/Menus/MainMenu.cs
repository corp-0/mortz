using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Menus.MainMenuAmbient;
using Mortz.Client.Settings;
using Mortz.Protocol.Net;

namespace Mortz.Client.Menus;

/// <summary>
/// Title menu: home, the server browser, hosting and settings. Pure UI;
/// ClientMain listens to the signals and runs the actual connection.
/// </summary>
[Meta(typeof(IAutoNode))]
public partial class MainMenu : Control
{
    [Signal]
    public delegate void HostRequestedEventHandler(int port, string playerName,
        string adminPassword, string serverName, bool allowJoinInProgress);

    [Signal]
    public delegate void NavigationRequestedEventHandler();

    [Export] private MenuBackdrop _backdrop = null!;
    [Export] private Control _homePanel = null!;
    [Export] private ServerBrowser _browser = null!;
    [Export] private CustomizationScreen _customizationScreen = null!;
    [Export] private Control _hostPanel = null!;
    [Export] private LineEdit _serverNameEdit = null!;
    [Export] private LineEdit _portEdit = null!;
    [Export] private LineEdit _adminPasswordEdit = null!;
    [Export] private CheckButton _allowJip = null!;
    [Export] private Label _status = null!;
    [Export] private AnimationPlayer _player = null!;

    [Dependency]
    private ClientSettings Settings => this.DependOn<ClientSettings>();

    private PendingAction _pendingAction;

    private enum PendingAction
    {
        NONE,
        JOIN,
        HOST,
    }

    public override void _Notification(int what) => this.Notify(what);

    public override void _Ready()
    {
        _portEdit.Text = NetConfig.DEFAULT_PORT.ToString();
        _browser.BackRequested += ShowHome;
        _customizationScreen.BackRequested += OnCustomizationBackRequested;
        _customizationScreen.Saved += OnCustomizationSaved;

        if (_backdrop.HasAnimatedBackground)
        {
            return;
        }

        _homePanel.Show();
        SetProcessInput(false);
    }

    public override void _ExitTree()
    {
        _browser.BackRequested -= ShowHome;
        _customizationScreen.BackRequested -= OnCustomizationBackRequested;
        _customizationScreen.Saved -= OnCustomizationSaved;
    }

    public override void _Input(InputEvent @event)
    {
        if (@event.IsPressed())
            StartIntro();
    }

    public void AutoStartIntro()
    {
        if (_backdrop.HasAnimatedBackground)
            StartIntro();
    }

    private void StartIntro()
    {
        _player.Play("start_sequence");
        _backdrop.StartSequence();
        SetProcessInput(false);
    }

    public void SetStatus(string text) => _status.Text = text;

    public void ShowHome() => ShowPanel(_homePanel);

    private void ShowPanel(Control panel)
    {
        _homePanel.Visible = panel == _homePanel;
        _browser.Visible = panel == _browser;
        _customizationScreen.Visible = panel == _customizationScreen;
        _hostPanel.Visible = panel == _hostPanel;
    }

    public void OnJoinMenuPressed()
    {
        EmitSignal(SignalName.NavigationRequested);
        SetStatus("");
        if (!HasIdentity(PendingAction.JOIN))
            return;
        OpenBrowser();
    }

    public void OnHostMenuPressed()
    {
        EmitSignal(SignalName.NavigationRequested);
        SetStatus("");
        if (!HasIdentity(PendingAction.HOST))
            return;
        OpenHostPanel();
    }

    public void OnCustomizationPressed()
    {
        EmitSignal(SignalName.NavigationRequested);
        SetStatus("");
        _pendingAction = PendingAction.NONE;
        ShowPanel(_customizationScreen);
        _customizationScreen.Open();
    }

    public void OnBackPressed()
    {
        EmitSignal(SignalName.NavigationRequested);
        SetStatus("");
        ShowPanel(_homePanel);
    }

    public void OnExitPressed() => GetTree().Quit();

    public void OnHostConfirmed()
    {
        if (!int.TryParse(_portEdit.Text.Trim(), out int port) || port is < 1 or > 65535)
        {
            SetStatus("Invalid port.");
            return;
        }
        EmitSignal(SignalName.HostRequested, port, Settings.PlayerName,
            _adminPasswordEdit.Text, _serverNameEdit.Text.Trim(), _allowJip.ButtonPressed);
    }

    private bool HasIdentity(PendingAction action)
    {
        if (Settings.HasIdentity)
            return true;
        _pendingAction = action;
        ShowPanel(_customizationScreen);
        _customizationScreen.Open("Pick your name and appearance before you play.");
        return false;
    }

    private void OnCustomizationSaved()
    {
        PendingAction action = _pendingAction;
        _pendingAction = PendingAction.NONE;
        if (action == PendingAction.JOIN)
        {
            OpenBrowser();
            return;
        }
        if (action == PendingAction.HOST)
        {
            OpenHostPanel();
            return;
        }
        ShowHome();
    }

    private void OnCustomizationBackRequested()
    {
        _pendingAction = PendingAction.NONE;
        ShowHome();
    }

    private void OpenBrowser()
    {
        ShowPanel(_browser);
        _browser.Open();
    }

    private void OpenHostPanel()
    {
        ShowPanel(_hostPanel);
        _serverNameEdit.GrabFocus();
    }
}
