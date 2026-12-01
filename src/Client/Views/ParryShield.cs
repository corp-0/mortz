using Godot;
using Mortz.Client.Replication;
using Mortz.Core.Sim;

namespace Mortz.Client.Views;

[GlobalClass]
public partial class ParryShield : PlayerVfx
{
    [Export] private Color _color = new(0.4f, 0.9f, 1f, 0.8f);

    private float _radius;

    public override void Configure(PlayerStats stats)
    {
        _radius = stats.ParryRadius;
        QueueRedraw();
    }

    public override void Apply(in RenderPlayer player, PlayerViewTransition transitions) =>
        Visible = player.Simulation.ParryTicks > 0;

    public override void _Draw() =>
        DrawArc(Vector2.Zero, _radius, 0, MathF.Tau, 48, _color, 2f, antialiased: true);
}
