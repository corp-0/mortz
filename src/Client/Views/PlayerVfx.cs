using Godot;

namespace Mortz.Client.Views;

[GlobalClass]
public abstract partial class PlayerVfx : Node2D
{
    public abstract void Apply(in PlayerViewState state, in PlayerVisualPose pose);
}

public readonly record struct PlayerVisualPose(
    Texture2D HelmetTexture,
    Texture2D BodyTexture,
    bool FlipH,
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
        body.Texture = BodyTexture;
        body.FlipH = FlipH;
        body.Visible = BodyVisible;
    }

    public void ApplyAppearance(Sprite2D body, Sprite2D helmet)
    {
        ApplyBody(body);
        helmet.Texture = HelmetTexture;
        helmet.FlipH = FlipH;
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
