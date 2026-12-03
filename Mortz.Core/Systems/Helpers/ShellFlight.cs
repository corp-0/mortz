using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Sim.Modifiers;
using Mortz.Core.Terrain;

namespace Mortz.Core.Systems.Helpers;

public static class ShellFlight
{
    public static (Vec2 At, Vec2 Speed) Launch(Vec2 feet, Vec2 bodyVelocity, byte aim, CombatSnapshot combat)
    {
        Vec2 direction = PlayerInput.AimToDir(aim);
        Vec2 at = BodyShape.FindCenter(feet) + direction * SimConfig.MORTAR_MUZZLE_OFFSET;
        Vec2 speed = direction * combat.MortarSpeed + bodyVelocity * combat.MortarInherit;
        return (at, speed);
    }

    public static bool Fly(TerrainMask terrain, CombatSnapshot combat, MapZones zones, ref Vec2 at, ref Vec2 speed)
    {
        float gravity = SituationEffects.ResolveFirstZoneStat(at, zones, Stat.MORTAR_GRAVITY, combat.MortarGravity);
        speed = speed with { Y = MathF.Min(speed.Y + gravity * SimConfig.DT, combat.MortarMaxFall) };
        float length = speed.Length();
        float distance = length * SimConfig.DT;
        if (distance < 1e-3f)
            return false;
        Vec2 direction = speed / length;
        Vec2 lastClear = at;
        for (float moved = 0; moved < distance; moved += 1f)
        {
            at += direction * MathF.Min(1f, distance - moved);
            Vec2 nose = at + direction * SimConfig.MORTAR_NOSE_OFFSET;
            int hitX = (int)nose.X;
            int hitY = (int)nose.Y;
            if (!terrain.IsSolid(hitX, hitY))
            {
                lastClear = at;
                continue;
            }

            Vec2 normal = terrain.SurfaceNormal(hitX, hitY, direction);
            float incidence = -Vec2.Dot(direction, normal);
            bool isGlancing = incidence is > 0 and < SimConfig.MORTAR_RICOCHET_MAX_INCIDENCE;
            if (length >= SimConfig.MORTAR_RICOCHET_MIN_SPEED && isGlancing)
            {
                at = lastClear;
                speed = (speed - normal * (2f * Vec2.Dot(speed, normal))) * SimConfig.MORTAR_RICOCHET_SPEED_RETENTION;
                return false;
            }

            at = FindOutsideContact(terrain, nose, direction);
            return true;
        }

        return false;
    }

    public static bool IsDeflected(Vec2 at, Vec2 velocity, Vec2 feet, float radius)
    {
        Vec2 toCenter = BodyShape.FindCenter(feet) - at;
        if (toCenter.LengthSquared() > radius * radius)
            return false;
        return Vec2.Dot(velocity, toCenter) > 0;
    }

    private static Vec2 FindOutsideContact(TerrainMask terrain, Vec2 nose, Vec2 direction)
    {
        Vec2 contact = nose;
        int limit = terrain.Width + terrain.Height;
        for (int i = 0; i < limit && terrain.IsSolid((int)contact.X, (int)contact.Y); i++)
        {
            contact -= direction;
        }

        return contact;
    }
}
