using Godot;
using Mortz.Client.Audio;
using Mortz.Client.Replication;

namespace Mortz.Client.Views;

[GlobalClass]
public partial class HitFlash : PlayerVfx
{
    [Export] private float _duration = 0.2f;
    [Export] private Color _color = Colors.Red;

    private PlayerRig _rig = null!;
    private float _remaining;

    public override void Attach(PlayerRig rig, ISfx sfx) => _rig = rig;

    public override void Apply(in RenderPlayer player, PlayerViewTransition transitions)
    {
        if (transitions.HasFlag(PlayerViewTransition.TOOK_DAMAGE))
            _remaining = _duration;
    }

    public override void _Process(double delta)
    {
        if (_remaining <= 0f)
            return;
        _remaining = MathF.Max(0f, _remaining - (float)delta);
        _rig.Modulate = Colors.White.Lerp(_color, _remaining / _duration);
    }
}
