using Godot;
using Mortz.Client.Replication;

namespace Mortz.Client.Views;

[GlobalClass]
public partial class DashDust : PlayerVfx
{
    [Export] private CpuParticles2D _particles = null!;

    public override void Apply(in RenderPlayer player, PlayerViewTransition transitions)
    {
        if (transitions.HasFlag(PlayerViewTransition.DASHED))
            _particles.Restart();
    }
}
