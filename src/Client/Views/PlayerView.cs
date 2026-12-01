using Godot;
using Mortz.Client.Audio;
using Mortz.Client.Players;
using Mortz.Client.Replication;
using Mortz.Client.Ui;
using Mortz.Core.Match.Teams;
using Mortz.Core.Sim;
using Mortz.Extensions;

namespace Mortz.Client.Views;

/// <summary>
/// Visual shell for one player, local or remote. GameView owns the lifecycle
/// and pushes state in through Apply every frame; nothing here simulates or
/// talks to the network. The scene root sits at the body center, so position
/// math converts from the sim's feet-midpoint convention.
/// </summary>
public partial class PlayerView : Node2D
{
    private const int IMMUNITY_TOGGLES_PER_SECOND = 10;
    private const byte IMMUNITY_FLICKER_TICKS = SimConfig.TICK_RATE / IMMUNITY_TOGGLES_PER_SECOND;

    [Export] private PlayerRig _rig = null!;
    [Export] private PlayerReloadIndicator _reloadBar = null!;
    [Export] private Label _nameplate = null!;
    [Export] private AnimatedSprite2D _typingAnimation = null!;
    [Export] private SimBox _simBox = null!;
    [Export] private PlayerVfxPipeline _vfx = null!;

    private bool _isLocal;
    private RenderPlayer? _previous;

    public void Attach(ISfx sfx) => _vfx.Attach(_rig, sfx);

    /// <summary>Called before the first Apply (PlayerViewManager does) and again
    /// whenever this player's replicated stats change.</summary>
    public void Configure(PlayerStats stats)
    {
        _reloadBar.Configure(stats);
        _vfx.Configure(stats);
    }

    /// <summary>Only remote players wear a nameplate; you know who you are.</summary>
    public void SetIsLocal(bool isLocal)
    {
        _isLocal = isLocal;
        _nameplate.Visible = !isLocal;
    }

    /// <summary>Nameplates wear the team color; body tint stays free for the
    /// hit flash. No team means the neutral color, as when teams turn off.</summary>
    public void ShowIdentity(ClientPlayer player)
    {
        _nameplate.Text = player.Name;
        _nameplate.Modulate = player.Team is Team team ? TeamColors.For(team) : Colors.White;
        _rig.Wear(player.Appearance);
    }

    // Everyone sees the chat balloon, including the typist.
    public void SetTyping(bool typing)
    {
        if (_typingAnimation.Visible == typing)
            return;
        _typingAnimation.Visible = typing;
        if (typing)
            _typingAnimation.Play();
        else
            _typingAnimation.Stop();
    }

    public void SetSimBoxVisible(bool visible) => _simBox.Visible = visible;

    public void Apply(in RenderPlayer next, bool playTransitions = true)
    {
        PlayerState player = next.Simulation;
        PlayerViewTransition transitions = PlayerViewTransition.NONE;
        if (playTransitions && _previous is RenderPlayer previous)
            transitions = PlayerViewTransitions.Between(previous.Simulation, player, _isLocal);

        // Dead = gibbed: no body to show. Position keeps tracking so the local
        // player's camera lingers on the death spot until the respawn.
        Visible = player.IsAlive;
        _rig.Visible = SpawnProtectedSpriteVisible(player.SpawnImmunityTicks);
        _reloadBar.Apply(player.Ammo, player.ReloadTicks);
        Position = player.BodyCenter.ToVector2();
        _rig.Aim(player.Aim);
        _vfx.Apply(next, transitions);
        _previous = next;
    }

    private static bool SpawnProtectedSpriteVisible(byte immunityTicks) =>
        immunityTicks == 0 || (immunityTicks / IMMUNITY_FLICKER_TICKS & 1) == 0;
}
