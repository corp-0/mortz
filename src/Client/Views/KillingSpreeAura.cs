using Godot;
using Mortz.Client.Audio;
using Mortz.Client.Replication;
using Mortz.Core.Match.Events;

namespace Mortz.Client.Views;

[GlobalClass]
public partial class KillingSpreeAura : PlayerVfx
{
    [Export] private KillingSpreeTier[] _tiers = [];
    [Export] private SpriteMirror _glint = null!;
    [Export] private PackedScene _afterimageScene = null!;

    [Export(PropertyHint.Range, "0.0,5.0,0.1")]
    private float _minimumMovement = 0.75f;

    [Export] private Color _blueShadow = new(0.12f, 0.28f, 0.85f);
    [Export] private Color _blueHighlight = new(0.38f, 0.95f, 1f);
    [Export] private Color _violetShadow = new(0.45f, 0.12f, 0.85f);
    [Export] private Color _violetHighlight = new(1f, 0.42f, 1f);

    private readonly List<Afterimage> _afterimages = [];
    private PlayerRig _rig = null!;
    private KillingSpreeTier? _tier;
    private int _magnitude = -1;
    private float _sinceAfterimage = float.MaxValue;
    private Vector2? _previousPosition;
    private int _paletteIndex;

    public override void _Ready()
    {
        Visible = false;
        SetProcess(false);
    }

    public override void Attach(PlayerRig rig, ISfx sfx)
    {
        _rig = rig;
        _glint.Attach(rig);
    }

    public override void Apply(in RenderPlayer player, PlayerViewTransition transitions)
    {
        ShowMagnitude(player.Presentation.KillingSpreeMagnitude);
        Vector2 position = _rig.GlobalPosition;
        Vector2 movement = _previousPosition is Vector2 previous ? position - previous : Vector2.Zero;
        _previousPosition = position;
        if (_tier == null)
            return;

        _glint.Follow();
        if (!_rig.IsVisibleInTree())
            return;
        if (_sinceAfterimage < _tier.TrailInterval)
            return;
        if (movement.LengthSquared() < _minimumMovement * _minimumMovement)
            return;
        AddAfterimage(_tier);
        _sinceAfterimage = 0f;
    }

    public override void _Process(double delta)
    {
        if (_tier == null)
            return;
        _sinceAfterimage += (float)delta;

        for (int i = _afterimages.Count - 1; i >= 0; i--)
        {
            Afterimage afterimage = _afterimages[i];
            afterimage.Age += (float)delta;
            float progress = afterimage.Age / _tier.TrailLifetime;
            if (progress >= 1f)
            {
                RemoveAfterimage(i);
                continue;
            }

            afterimage.Mirror.SetShaderParameter("opacity", _tier.TrailOpacity * (1f - progress));
        }
    }

    private void ShowMagnitude(int magnitude)
    {
        if (_magnitude == magnitude)
            return;
        _magnitude = magnitude;
        int tierIndex = Streaks.GetTier(magnitude);
        if (tierIndex < 0 || _tiers.Length == 0)
        {
            Deactivate();
            return;
        }

        Activate(_tiers[Math.Min(tierIndex, _tiers.Length - 1)]);
    }

    private void Activate(KillingSpreeTier tier)
    {
        _tier = tier;
        Visible = true;
        SetProcess(true);
        while (_afterimages.Count > tier.MaxAfterimages)
        {
            RemoveAfterimage(0);
        }

        _glint.SetShaderParameter("sweep_duration", tier.GlintDuration);
        _glint.SetShaderParameter("pause_duration", tier.GlintPause);
        _glint.SetShaderParameter("shine_size", tier.GlintSize);
    }

    private void Deactivate()
    {
        _tier = null;
        Visible = false;
        SetProcess(false);
        for (int i = _afterimages.Count - 1; i >= 0; i--)
        {
            RemoveAfterimage(i);
        }
    }

    private void AddAfterimage(KillingSpreeTier tier)
    {
        while (_afterimages.Count >= tier.MaxAfterimages)
        {
            RemoveAfterimage(0);
        }

        SpriteMirror mirror = _afterimageScene.Instantiate<SpriteMirror>();
        AddChild(mirror);
        mirror.Attach(_rig);
        mirror.Follow();
        bool useBlue = _paletteIndex++ % 2 == 0;
        mirror.SetShaderParameter("shadow_color", useBlue ? _blueShadow : _violetShadow);
        mirror.SetShaderParameter("highlight_color", useBlue ? _blueHighlight : _violetHighlight);
        mirror.SetShaderParameter("opacity", tier.TrailOpacity);
        _afterimages.Add(new Afterimage(mirror));
    }

    private void RemoveAfterimage(int index)
    {
        _afterimages[index].Mirror.QueueFree();
        _afterimages.RemoveAt(index);
    }

    private sealed class Afterimage(SpriteMirror mirror)
    {
        public SpriteMirror Mirror { get; } = mirror;
        public float Age { get; set; }
    }
}
