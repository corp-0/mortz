using Mortz.Client.Presentation;

namespace Mortz.Client.Views;

/// <summary>Edge detection for one-shot presentation effects. Keeping this
/// separate from scene mutation makes prediction reconciliation rules explicit
/// and testable.</summary>
public static class PlayerViewTransitions
{
    private const int LOCAL_DASH_CORRECTION_SLACK = 5;

    public static PlayerViewTransition Between(
        in RenderBody previous,
        in RenderBody next,
        bool isLocal)
    {
        PlayerViewTransition transitions = PlayerViewTransition.NONE;
        if (previous.ParryTicks == 0 && next.ParryTicks > 0)
            transitions |= PlayerViewTransition.PARRY_RAISED;
        bool wasReloading = previous is { ReloadTicks: > 0, IsAlive: true };
        bool isReloading = next is { ReloadTicks: > 0, IsAlive: true };
        if (isReloading && (!wasReloading || next.Ammo > previous.Ammo))
            transitions |= PlayerViewTransition.SHELL_RELOAD_STARTED;
        if (wasReloading && !isReloading)
            transitions |= PlayerViewTransition.RELOAD_STOPPED;
        int dashRise = isLocal ? LOCAL_DASH_CORRECTION_SLACK : 1;
        if (next.DashCooldownTicks - previous.DashCooldownTicks >= dashRise)
            transitions |= PlayerViewTransition.DASHED;
        if (next.Health < previous.Health)
            transitions |= PlayerViewTransition.TOOK_DAMAGE;
        return transitions;
    }
}
