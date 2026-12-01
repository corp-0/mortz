using Godot;
using Mortz.Client.Audio;
using Mortz.Client.Replication;

namespace Mortz.Client.Views;

[GlobalClass]
public partial class ReloadSound : PlayerVfx
{
    private ISfx _sfx = null!;
    private SfxHandle _playing;

    public override void Attach(PlayerRig rig, ISfx sfx) => _sfx = sfx;

    public override void Apply(in RenderPlayer player, PlayerViewTransition transitions)
    {
        if (transitions.HasFlag(PlayerViewTransition.SHELL_RELOAD_STARTED))
        {
            _playing.Stop();
            _playing = _sfx.PlayAttached(_sfx.Sounds.MortarReload, this);
        }
        else if (transitions.HasFlag(PlayerViewTransition.RELOAD_STOPPED))
        {
            _playing.Stop();
            _playing = default;
        }
    }

    public override void _ExitTree() => _playing.Stop();
}
