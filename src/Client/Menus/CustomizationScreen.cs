using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Settings;
using Mortz.Client.Views;
using Mortz.Core.Components;
using Mortz.Core.Identity;

namespace Mortz.Client.Menus;

/// <summary>Edits the local player's appearance and identity.</summary>
[Meta(typeof(IAutoNode))]
public partial class CustomizationScreen : Control
{
    [Signal] public delegate void BackRequestedEventHandler();
    [Signal] public delegate void SavedEventHandler();

    [Export] private LineEdit _playerNameEdit = null!;
    [Export] private PlayerRig _preview = null!;
    [Export] private Label _helmetPosition = null!;
    [Export] private Label _bodyPosition = null!;
    [Export] private Label _armorColorPosition = null!;
    [Export] private Label _status = null!;

    private Appearance _selected;

    [Dependency]
    private ClientSettings Settings => this.DependOn<ClientSettings>();

    public override void _Notification(int what) => this.Notify(what);

    public void Open(string prompt = "")
    {
        _playerNameEdit.Text = Settings.PlayerName;
        ShowSelection(Settings.Appearance);
        _status.Text = prompt;
        _playerNameEdit.GrabFocus();
    }

    // ---- button handlers (connected in CustomizationScreen.tscn) ----

    public void OnSavePressed()
    {
        Settings.SetIdentity(_playerNameEdit.Text, _selected);
        _playerNameEdit.Text = Settings.PlayerName;
        if (!Settings.HasIdentity)
        {
            _status.Text = "Choose a name before playing.";
            return;
        }
        EmitSignal(SignalName.Saved);
    }

    public void OnPreviousHelmetStylePressed() => ShowSelection(_selected with { Helmet = Step(_selected.Helmet, -1, AppearanceLimits.HELMET_COUNT) });

    public void OnNextHelmetStylePressed() => ShowSelection(_selected with { Helmet = Step(_selected.Helmet, 1, AppearanceLimits.HELMET_COUNT) });

    public void OnPreviousBodyPressed() => ShowSelection(_selected with { Body = Step(_selected.Body, -1, AppearanceLimits.BODY_COUNT) });

    public void OnNextBodyPressed() => ShowSelection(_selected with { Body = Step(_selected.Body, 1, AppearanceLimits.BODY_COUNT) });

    public void OnPreviousColorPressed() => ShowSelection(_selected with { ArmorColor = (ArmorColor)Step((byte)_selected.ArmorColor, -1, AppearanceLimits.ArmorColorCount) });

    public void OnNextColorPressed() => ShowSelection(_selected with { ArmorColor = (ArmorColor)Step((byte)_selected.ArmorColor, 1, AppearanceLimits.ArmorColorCount) });

    public void OnBackPressed() => EmitSignal(SignalName.BackRequested);

    private static byte Step(byte value, int direction, int count) =>
        (byte)((value + direction + count) % count);

    private void ShowSelection(Appearance appearance)
    {
        _selected = appearance;
        _preview.Wear(appearance.Helmet, appearance.Body);
        _helmetPosition.Text = $"Helmet: {appearance.Helmet + 1} / {AppearanceLimits.HELMET_COUNT}";
        _bodyPosition.Text = $"Body: {appearance.Body + 1} / {AppearanceLimits.BODY_COUNT}";
        _armorColorPosition.Text = $"Color: {FormatColorName(appearance.ArmorColor)}";
    }

    private static string FormatColorName(ArmorColor color)
    {
        string name = color.ToString();
        return name[..1] + name[1..].ToLowerInvariant();
    }
}
