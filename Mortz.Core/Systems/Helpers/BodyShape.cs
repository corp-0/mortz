using Mortz.Core.Sim;
using Mortz.Core.Terrain;

namespace Mortz.Core.Systems.Helpers;

internal static class BodyShape
{
    public static Vec2 FindCenter(Vec2 feet) => feet with { Y = feet.Y - SimConfig.PLAYER_HALF_HEIGHT };

    public static bool IsInside(Vec2 feet, Vec2 point)
    {
        if (point.X < feet.X - SimConfig.PLAYER_HALF_WIDTH || point.X >= feet.X + SimConfig.PLAYER_HALF_WIDTH)
            return false;
        return point.Y >= feet.Y - SimConfig.PLAYER_HALF_HEIGHT * 2 && point.Y < feet.Y;
    }

    public static bool IsBlocked(TerrainMask terrain, Vec2 feet) =>
        terrain.RectSolid(feet.X - SimConfig.PLAYER_HALF_WIDTH, feet.Y - SimConfig.PLAYER_HALF_HEIGHT * 2,
            feet.X + SimConfig.PLAYER_HALF_WIDTH, feet.Y);

    public static bool IsOnGround(TerrainMask terrain, Vec2 feet) =>
        terrain.RectSolid(feet.X - SimConfig.PLAYER_HALF_WIDTH, feet.Y, feet.X + SimConfig.PLAYER_HALF_WIDTH, feet.Y + 1);

    public static int FindWall(TerrainMask terrain, Vec2 feet)
    {
        float top = feet.Y - SimConfig.PLAYER_HALF_HEIGHT * 2 + 2;
        float bottom = feet.Y - 4;
        float left = feet.X - SimConfig.PLAYER_HALF_WIDTH;
        float right = feet.X + SimConfig.PLAYER_HALF_WIDTH;
        if (terrain.RectSolid(left - 1, top, left, bottom))
            return -1;
        if (terrain.RectSolid(right, top, right + 1, bottom))
            return 1;
        return 0;
    }
}
