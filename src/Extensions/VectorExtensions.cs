using Godot;
using Mortz.Core.Sim;

namespace Mortz.Extensions;

public static class VectorExtensions
{
    public static Vector2 ToVector2(this Vec2 vector) => new(vector.X, vector.Y);

    public static Vec2 ToVec2(this Vector2 vector) => new(vector.X, vector.Y);
}
