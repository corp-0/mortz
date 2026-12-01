using Godot;
using Mortz.Client.Audio;
using Mortz.Client.Replication;
using Mortz.Core.Sim;

namespace Mortz.Client.Views;

[GlobalClass]
public partial class PlayerVfxPipeline : Node2D
{
    private readonly List<PlayerVfx> _effects = [];

    public void Attach(PlayerRig rig, ISfx sfx)
    {
        foreach (Node child in GetChildren())
        {
            if (child is not PlayerVfx effect)
                continue;
            effect.Attach(rig, sfx);
            _effects.Add(effect);
        }
    }

    public void Configure(PlayerStats stats)
    {
        foreach (PlayerVfx effect in _effects)
        {
            effect.Configure(stats);
        }
    }

    public void Apply(in RenderPlayer player, PlayerViewTransition transitions)
    {
        foreach (PlayerVfx effect in _effects)
        {
            effect.Apply(player, transitions);
        }
    }
}
