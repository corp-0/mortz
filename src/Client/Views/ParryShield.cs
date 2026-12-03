using Godot;
using Mortz.Client.Presentation;

namespace Mortz.Client.Views;

[GlobalClass]
public partial class ParryShield : PlayerVfx
{
    [Export] private Color _color = new(0.4f, 0.9f, 1f, 0.8f);

    private float _radius;

    public override void Apply(in RenderBody player, PlayerViewTransition transitions)
    {
        Visible = player.ParryTicks > 0;
        if (Mathf.IsEqualApprox(_radius, player.ParryRadius))
            return;
        _radius = player.ParryRadius;
        QueueRedraw();
    }

    public override void _Draw() =>
        DrawArc(Vector2.Zero, _radius, 0, MathF.Tau, 48, _color, 2f, antialiased: true);
}
