using Godot;
using Mortz.Protocol.Net.Roster;

namespace Mortz.Client.Views;

public partial class PlayerBody : Node2D
{
    [Export] private Sprite2D _helmet = null!;
    [Export] private Sprite2D _body = null!;

    public void Wear(PlayerAppearance appearance)
    {
        _helmet.Frame = appearance.Helmet;
        _body.Frame = appearance.Body;
    }

    public void FaceLeft(bool facingLeft)
    {
        _helmet.FlipH = facingLeft;
        _body.FlipH = facingLeft;
    }

    public SpritePose GetHelmetPose() => SpritePose.Capture(_helmet);

    public SpritePose GetBodyPose() => SpritePose.Capture(_body);
}
