using Godot;
using Mortz.Client.Audio;
using Mortz.Client.Replication;
using Mortz.Core.Sim;

namespace Mortz.Client.Views;

[GlobalClass]
public abstract partial class PlayerVfx : Node2D
{
    public virtual void Attach(PlayerRig rig, ISfx sfx)
    {
    }

    public virtual void Configure(PlayerStats stats)
    {
    }

    public abstract void Apply(in RenderPlayer player, PlayerViewTransition transitions);
}
