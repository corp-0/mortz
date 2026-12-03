using Godot;

namespace Mortz.Client.Views;

/// <summary>Presentation and range policy for the per-shell reload progress.</summary>
public partial class PlayerReloadIndicator : ProgressBar
{
    public void Apply(int ammo, int maxAmmo, int reloadTicks, int reloadPerShellTicks)
    {
        if (reloadTicks == 0)
        {
            Visible = false;
            return;
        }
        if (!Visible)
        {
            MinValue = ammo;
            MaxValue = maxAmmo;
            Visible = true;
        }
        Value = ammo + 1.0 - (double)reloadTicks / reloadPerShellTicks;
    }
}
