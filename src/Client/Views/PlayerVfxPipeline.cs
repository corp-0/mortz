using Godot;
using Mortz.Client.Audio;
using Mortz.Client.Presentation;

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

    public void Apply(in RenderBody player, PlayerViewTransition transitions)
    {
        foreach (PlayerVfx effect in _effects)
        {
            effect.Apply(player, transitions);
        }
    }
}
