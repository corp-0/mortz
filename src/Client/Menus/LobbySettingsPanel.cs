using System.Collections.Immutable;
using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Content;
using Mortz.Client.Session;
using Mortz.Client.Ui;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Extensions;

namespace Mortz.Client.Menus;

[Meta(typeof(IAutoNode))]
public partial class LobbySettingsPanel : PanelContainer
{
    [Export] private OptionButton _modePicker = null!;
    [Export] private OptionButton _mapPicker = null!;
    [Export] private TextureRect _mapPreview = null!;
    [Export] private Label _mapStatus = null!;
    [Export] private UiPropertySheet _rulesSheet = null!;
    [Export] private ConfigVariantSheet _victoryRulesSheet = null!;
    [Export] private ConfigVariantSheet _objectiveRulesSheet = null!;
    [Export] private ConfigVariantSheet _respawnRulesSheet = null!;
    [Export] private UiPropertySheet _physicsSheet = null!;
    [Export] private UiPropertySheet _combatSheet = null!;

    private readonly List<string> _mapIds = [];
    private readonly List<string> _modeIds = [];
    private MatchConfig _config = new();
    private bool _applyingState;
    private Selection? _selection;
    private string _previewMapId = "";
    private string _previewMapHash = "";
    private bool _wasAdmin;

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    private bool IsAdmin => Session.Admin.IsAdmin && Session.Player?.Has<Core.Components.Admin>() == true;

    public override void _Notification(int what) => this.Notify(what);

    public void OnReady()
    {
        _mapPicker.ItemSelected += OnMapSelected;
        _modePicker.ItemSelected += OnModeSelected;
        _rulesSheet.Build(ModeRulesUiMetadata.Categories, _config.Rules, OnConfigEdited);
        _victoryRulesSheet.Build(_config.Rules.EndCondition, OnVictoryRulesEdited);
        _objectiveRulesSheet.Build(_config.Rules.Objective, rules =>
        {
            _config.Rules.Objective = rules;
            OnConfigEdited();
        });
        _respawnRulesSheet.Build(_config.Rules.Respawn, rules =>
        {
            _config.Rules.Respawn = rules;
            OnConfigEdited();
        });
        _physicsSheet.Build(PhysicsUiMetadata.Categories, _config.Physics, OnConfigEdited);
        _combatSheet.Build(CombatUiMetadata.Categories, _config.Combat, OnConfigEdited);
        UpdateEditing(isAdmin: false);
    }

    public void OnResolved()
    {
        this.Subscribe(() => Session.WorldChanged += OnWorldChanged, () => Session.WorldChanged -= OnWorldChanged);
        OnWorldChanged(null);
    }

    public void OnExitTree()
    {
        _mapPicker.ItemSelected -= OnMapSelected;
        _modePicker.ItemSelected -= OnModeSelected;
    }

    private void OnWorldChanged(Dirty? changed)
    {
        if (ReadSelection() is not { } selection)
            return;
        if (IsAdmin != _wasAdmin)
        {
            _wasAdmin = IsAdmin;
            UpdateEditing(_wasAdmin);
        }

        if (selection == _selection)
            return;
        _selection = selection;
        _config = selection.Config.ToMutable();
        ApplyMapOptions(selection);
        ApplyModeOptions(selection);
        _rulesSheet.UpdateModel(_config.Rules);
        _victoryRulesSheet.UpdateModel(_config.Rules.EndCondition);
        _objectiveRulesSheet.UpdateModel(_config.Rules.Objective);
        _respawnRulesSheet.UpdateModel(_config.Rules.Respawn);
        _physicsSheet.UpdateModel(_config.Physics);
        _combatSheet.UpdateModel(_config.Combat);
        UpdateEditing(IsAdmin);
        UpdatePreview(selection);
    }

    private Selection? ReadSelection()
    {
        World world = Session.World;
        if (world.FindSingle<Core.Components.Session>() is not (Entity session, _))
            return null;
        MatchConfigSnapshot config = new(session.Get<ModeRulesSetting>().Value, session.Get<PhysicsSetting>().Value,
            session.Get<CombatSetting>().Value);
        MapChoice map = session.Get<MapChoice>();
        List<(string Id, string Name)> maps = [];
        foreach ((Entity _, MapOption option) in world.Query<MapOption>())
        {
            maps.Add((option.Id, option.Name));
        }

        List<(string Id, string Name)> modes = [];
        List<string> matching = [];
        foreach ((Entity _, ModeOption option, ModeRulesSetting rules) in world.Query<ModeOption, ModeRulesSetting>())
        {
            modes.Add((option.Id, option.Name));
            if (GameModes.IsSameMode(rules.Value, config.Rules))
                matching.Add(option.Id);
        }

        string? modeId = matching.Count == 1 ? matching[0] : null;
        return new Selection(config, map.Id, map.Hash, modeId, [.. maps], [.. modes]);
    }

    private void ApplyMapOptions(Selection selection)
    {
        _applyingState = true;
        _mapPicker.Clear();
        _mapIds.Clear();
        int selected = -1;
        foreach ((string Id, string Name) option in selection.Maps)
        {
            if (option.Id == selection.MapId)
                selected = _mapIds.Count;
            _mapIds.Add(option.Id);
            _mapPicker.AddItem(option.Name);
        }
        if (selected >= 0)
            _mapPicker.Select(selected);
        _applyingState = false;
    }

    /// <summary>A null mode means no official mode matches the config, which is
    /// what the disabled Custom item is for.</summary>
    private void ApplyModeOptions(Selection selection)
    {
        _applyingState = true;
        _modePicker.Clear();
        _modeIds.Clear();
        int selected = -1;
        foreach ((string Id, string Name) option in selection.Modes)
        {
            if (option.Id == selection.ModeId)
                selected = _modeIds.Count;
            _modeIds.Add(option.Id);
            _modePicker.AddItem(option.Name);
        }
        if (selection.ModeId == null)
        {
            selected = _modePicker.ItemCount;
            _modePicker.AddItem("Custom");
            _modePicker.SetItemDisabled(selected, true);
        }
        _modePicker.Select(selected);
        _applyingState = false;
    }

    private void OnModeSelected(long index)
    {
        if (_applyingState || !IsAdmin || index < 0)
            return;
        if (index >= _modeIds.Count)
            return;
        Session.Send(new EditMode(_modeIds[(int)index]));
    }

    private void OnConfigEdited()
    {
        if (!IsAdmin)
            return;
        Session.Send(new EditRules([.. _config.ToBytes()]));
    }

    private void OnVictoryRulesEdited(EndConditionRules victory)
    {
        _config.Rules.EndCondition = victory;
        OnConfigEdited();
    }

    private void OnMapSelected(long index)
    {
        if (_applyingState || !IsAdmin || index < 0 || index >= _mapIds.Count)
            return;
        Session.Send(new EditMap(_mapIds[(int)index]));
    }

    private void UpdatePreview(Selection selection)
    {
        if (_previewMapId == selection.MapId && _previewMapHash == selection.MapHash)
            return;
        _previewMapId = selection.MapId;
        _previewMapHash = selection.MapHash;
        MapPackage? map = GameContent.Load()?.LoadMap(selection.MapId);
        if (map == null)
        {
            _mapPreview.Texture = null;
            _mapStatus.Text =
                $"Map '{selection.MapId}' isn't installed locally, so there's no preview.";
            return;
        }

        Image combined = ComposePreview(map);
        _mapPreview.Texture = ImageTexture.CreateFromImage(combined);
        string mismatch = StringComparer.Ordinal.Equals(map.Hash, selection.MapHash)
            ? ""
            : ", local package differs from server";
        _mapStatus.Text = $"{map.DisplayName} - {map.Width}x{map.Height} - " +
                          $"suggested {map.SuggestedPlayers} players{mismatch}";
    }

    private void UpdateEditing(bool isAdmin)
    {
        bool canEdit = isAdmin && _selection != null;
        _modePicker.Disabled = !canEdit;
        _mapPicker.Disabled = !canEdit;
        _rulesSheet.SetEditable(canEdit);
        _victoryRulesSheet.SetEditable(canEdit);
        _objectiveRulesSheet.SetEditable(canEdit);
        _respawnRulesSheet.SetEditable(canEdit);
        _physicsSheet.SetEditable(canEdit);
        _combatSheet.SetEditable(canEdit);
    }

    // BlendRect requires matching formats.
    public static Image ComposePreview(MapPackage map)
    {
        Image combined = (Image)map.Background.Duplicate();
        combined.Convert(Image.Format.Rgba8);
        Rect2I area = new(0, 0, map.Width, map.Height);
        combined.BlendRect(Rgba(map.Solid), area, Vector2I.Zero);
        combined.BlendRect(Rgba(map.Destructible), area, Vector2I.Zero);
        return combined;
    }

    // Package images are shared.
    private static Image Rgba(Image layer)
    {
        if (layer.GetFormat() == Image.Format.Rgba8)
            return layer;
        Image converted = (Image)layer.Duplicate();
        converted.Convert(Image.Format.Rgba8);
        return converted;
    }

    private sealed record Selection(
        MatchConfigSnapshot Config,
        string MapId,
        string MapHash,
        string? ModeId,
        ImmutableArray<(string Id, string Name)> Maps,
        ImmutableArray<(string Id, string Name)> Modes)
    {
        public bool Equals(Selection? other) =>
            other is not null && Config == other.Config && MapId == other.MapId && MapHash == other.MapHash &&
            ModeId == other.ModeId && Maps.SequenceEqual(other.Maps) && Modes.SequenceEqual(other.Modes);

        public override int GetHashCode() => HashCode.Combine(MapId, ModeId, Maps.Length, Modes.Length);
    }
}
