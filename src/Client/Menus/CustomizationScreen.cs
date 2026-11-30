using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Settings;
using Mortz.Core.Sim;

namespace Mortz.Client.Menus;

/// <summary>Edits the local player's appearance and identity.</summary>
[Meta(typeof(IAutoNode))]
public partial class CustomizationScreen : Control
{
    [Signal] public delegate void BackRequestedEventHandler();
    [Signal] public delegate void SavedEventHandler();

    [Export] private LineEdit _playerNameEdit = null!;
    [Export] private TextureRect _helmetPreview = null!;
    [Export] private Label _helmetPosition = null!;
    [Export] private Label _bodyPosition = null!;
    [Export] private Label _armorColorPosition = null!;
    [Export] private Texture2D _helmetSheet = null!;
    [Export] private Texture2D _bodySheet = null!;
    [Export] private TextureRect _bodyPreview = null!;
    [Export] private Label _status = null!;

    private int _selectedHelmetStyle;
    private int _selectedBodyStyle;
    private int _selectedArmorColor;

    [Dependency]
    private ClientSettings Settings => this.DependOn<ClientSettings>();

    public override void _Notification(int what) => this.Notify(what);

    public void Open(string prompt = "")
    {
        _playerNameEdit.Text = Settings.PlayerName;
        _selectedHelmetStyle = Settings.HelmetStyle;
        _selectedBodyStyle = Settings.BodyStyle;
        _selectedArmorColor = Settings.ArmorColor;
        UpdateHelmetPreview();
        UpdateChoices();
        _status.Text = prompt;
        _playerNameEdit.GrabFocus();
    }

    // ---- button handlers (connected in CustomizationScreen.tscn) ----

    public void OnSavePressed()
    {
        Settings.SetAppearance(_playerNameEdit.Text, _selectedHelmetStyle, _selectedBodyStyle, _selectedArmorColor);
        _playerNameEdit.Text = Settings.PlayerName;
        if (!Settings.HasIdentity)
        {
            _status.Text = "Choose a name and helmet style before playing.";
            return;
        }
        EmitSignal(SignalName.Saved);
    }

    public void OnPreviousHelmetStylePressed() => SelectHelmetStyle(_selectedHelmetStyle - 1);

    public void OnNextHelmetStylePressed() => SelectHelmetStyle(_selectedHelmetStyle + 1);

    public void OnPreviousBodyPressed() => SelectBody(_selectedBodyStyle - 1);
    public void OnNextBodyPressed() => SelectBody(_selectedBodyStyle + 1);
    public void OnPreviousColorPressed() => SelectColor(_selectedArmorColor - 1);
    public void OnNextColorPressed() => SelectColor(_selectedArmorColor + 1);

    public void OnBackPressed() => EmitSignal(SignalName.BackRequested);

    private void SelectHelmetStyle(int style)
    {
        _selectedHelmetStyle = (style + SimConfig.APPEARANCE_STYLE_COUNT) % SimConfig.APPEARANCE_STYLE_COUNT;
        UpdateHelmetPreview();
    }

    private void SelectBody(int style)
    {
        _selectedBodyStyle = (style + SimConfig.APPEARANCE_STYLE_COUNT) % SimConfig.APPEARANCE_STYLE_COUNT;
        UpdatePreview();
        UpdateChoices();
    }

    private void SelectColor(int color)
    {
        _selectedArmorColor = (color + ArmorColorStates.Count) % ArmorColorStates.Count;
        UpdateChoices();
    }

    private void UpdateChoices()
    {
        _helmetPosition.Text = $"Helmet: {_selectedHelmetStyle + 1} / {SimConfig.APPEARANCE_STYLE_COUNT}";
        _bodyPosition.Text = $"Body: {_selectedBodyStyle + 1} / {SimConfig.APPEARANCE_STYLE_COUNT}";
        _armorColorPosition.Text = ArmorColorStates.Name(_selectedArmorColor);
    }

    private void UpdateHelmetPreview()
    {
        UpdatePreview();
        UpdateChoices();
    }

    private void UpdatePreview()
    {
        _bodyPreview.Texture = PreviewFrame(_bodySheet, _selectedBodyStyle);
        _helmetPreview.Texture = PreviewFrame(_helmetSheet, _selectedHelmetStyle);
    }

    private static AtlasTexture PreviewFrame(Texture2D sheet, int style)
    {
        int frameWidth = sheet.GetWidth() / SimConfig.APPEARANCE_SHEET_COLUMNS;
        int rows = (SimConfig.APPEARANCE_STYLE_COUNT + SimConfig.APPEARANCE_SHEET_COLUMNS - 1) / SimConfig.APPEARANCE_SHEET_COLUMNS;
        int frameHeight = sheet.GetHeight() / rows;
        int frame = style % SimConfig.APPEARANCE_STYLE_COUNT;
        return new AtlasTexture
        {
            Atlas = sheet,
            Region = new Rect2(frame % SimConfig.APPEARANCE_SHEET_COLUMNS * frameWidth,
                frame / SimConfig.APPEARANCE_SHEET_COLUMNS * frameHeight,
                frameWidth, frameHeight),
        };
    }
}
