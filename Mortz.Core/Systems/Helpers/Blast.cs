using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Terrain;

namespace Mortz.Core.Systems.Helpers;

public static class Blast
{
    public static int FindDamage(Vec2 feet, Vec2 center, CombatSnapshot combat)
    {
        float distance = (center - FindNearestPoint(feet, center)).Length();
        float core = combat.MortarCarveRadius * combat.BlastCoreFraction;
        if (distance <= core)
            return combat.MortarDamage;
        if (distance > combat.MortarCarveRadius)
            return 0;
        float t = (distance - core) / (combat.MortarCarveRadius - core);
        return (int)MathF.Round(combat.MortarDamage + (combat.BlastEdgeDamage - combat.MortarDamage) * t);
    }

    public static bool Reaches(TerrainMask terrain, Vec2 feet, Vec2 center)
    {
        float left = feet.X - SimConfig.PLAYER_HALF_WIDTH;
        float right = feet.X + SimConfig.PLAYER_HALF_WIDTH;
        float top = feet.Y - SimConfig.PLAYER_HALF_HEIGHT * 2;
        float bottom = feet.Y;
        Vec2[] samples =
        [
            FindNearestPoint(feet, center),
            BodyShape.FindCenter(feet),
            new(left, top),
            new(right, top),
            new(left, bottom),
            new(right, bottom),
        ];
        foreach (Vec2 sample in samples)
        {
            if (!terrain.SolidBetween(center.X, center.Y, sample.X, sample.Y))
                return true;
        }

        return false;
    }

    private static Vec2 FindNearestPoint(Vec2 feet, Vec2 center)
    {
        float x = Math.Clamp(center.X, feet.X - SimConfig.PLAYER_HALF_WIDTH, feet.X + SimConfig.PLAYER_HALF_WIDTH);
        float y = Math.Clamp(center.Y, feet.Y - SimConfig.PLAYER_HALF_HEIGHT * 2, feet.Y);
        return new Vec2(x, y);
    }
}
