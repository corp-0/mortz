using Godot;

namespace Mortz.Client.Views;

[GlobalClass]
public abstract partial class PlayerVfx : Node2D
{
    public abstract void Apply(in PlayerViewState state, in PlayerVisualPose pose);
}

public readonly record struct SpritePose(Texture2D Texture, int Hframes, int Vframes, int Frame, bool FlipH)
{
    public static SpritePose Capture(Sprite2D sprite) =>
        new(sprite.Texture, sprite.Hframes, sprite.Vframes, sprite.Frame, sprite.FlipH);

    public void ApplyTo(Sprite2D sprite)
    {
        sprite.Texture = Texture;
        sprite.Hframes = Hframes;
        sprite.Vframes = Vframes;
        sprite.Frame = Frame;
        sprite.FlipH = FlipH;
    }
}

public readonly record struct PlayerVisualPose(
    SpritePose Helmet,
    SpritePose Body,
    Texture2D LauncherTexture,
    Vector2 LauncherPosition,
    Vector2 LauncherScale,
    float AimRotation,
    bool LauncherFlipV,
    Vector2 Displacement,
    bool BodyVisible)
{
    public void ApplyBody(Sprite2D body)
    {
        Body.ApplyTo(body);
        body.Visible = BodyVisible;
    }

    public void ApplyAppearance(Sprite2D body, Sprite2D helmet)
    {
        ApplyBody(body);
        Helmet.ApplyTo(helmet);
        helmet.Visible = BodyVisible;
    }

    public void ApplyLauncher(Node2D aimPivot, Sprite2D launcher)
    {
        aimPivot.Rotation = AimRotation;
        aimPivot.Visible = BodyVisible;
        launcher.Texture = LauncherTexture;
        launcher.Position = LauncherPosition;
        launcher.Scale = LauncherScale;
        launcher.FlipV = LauncherFlipV;
    }
}
