using Godot;
using Mortz.Client.Audio;
using Mortz.Client.Presentation;

namespace Mortz.Client.Views;

[GlobalClass]
public abstract partial class PlayerVfx : Node2D
{
    public virtual void Attach(PlayerRig rig, ISfx sfx)
    {
    }

    public abstract void Apply(in RenderBody player, PlayerViewTransition transitions);
}
