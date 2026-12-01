using Godot;
using Mortz.Core.Sim;
using Mortz.Protocol.Net.Roster;

namespace Mortz.Client.Views;

public partial class PlayerRig : Node2D
{
    [Export] private Sprite2D _body = null!;
    [Export] private Sprite2D _helmet = null!;
    [Export] private Node2D _aimPivot = null!;
    [Export] private Sprite2D _launcher = null!;
    [Export] private bool _showLauncher = true;

    public override void _Ready() => _aimPivot.Visible = _showLauncher;

    public void Wear(PlayerAppearance appearance)
    {
        _helmet.Frame = appearance.Helmet;
        _body.Frame = appearance.Body;
    }

    public void Aim(byte aim)
    {
        Vec2 direction = PlayerInput.AimToDir(aim);
        _aimPivot.Rotation = MathF.Atan2(direction.Y, direction.X);
        // Rotation alone leaves the launcher upside down past 90 degrees;
        // flipping it across the barrel axis keeps the art upright while the
        // barrel stays on the aim. The body just faces wherever you aim.
        bool facingLeft = direction.X < 0f;
        _helmet.FlipH = facingLeft;
        _body.FlipH = facingLeft;
        _launcher.FlipV = facingLeft;
    }

    public Sprite2D[] GetLayers(PlayerRigLayers layers)
    {
        if (layers == PlayerRigLayers.WORN)
            return [_body, _helmet];
        return [_body, _launcher, _helmet];
    }
}
