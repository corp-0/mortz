using Godot;
using Mortz.Client.Audio;
using Mortz.Client.Replication;

namespace Mortz.Client.Views;

[GlobalClass]
public partial class ParrySound : PlayerVfx
{
    private ISfx _sfx = null!;

    public override void Attach(PlayerRig rig, ISfx sfx) => _sfx = sfx;

    public override void Apply(in RenderPlayer player, PlayerViewTransition transitions)
    {
        if (transitions.HasFlag(PlayerViewTransition.PARRY_RAISED))
            _sfx.PlayAttached(_sfx.Sounds.ParryRaise, this);
    }
}
