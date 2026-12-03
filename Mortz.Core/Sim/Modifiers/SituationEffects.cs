namespace Mortz.Core.Sim.Modifiers;

/// <summary>Effects for situational and zone modifiers. Wiring a new situation is its entry in
/// AppendModifiers (and the authored values in Modifiers).</summary>
public static class SituationEffects
{
    /// <summary>Flag order, so the mul phase composes identically everywhere.</summary>
    public static void AppendModifiers(Situations flags, List<StatsModifier> into)
    {
        if ((flags & Situations.ON_ICE) != 0)
            into.Add(Modifiers.Ice);
        if ((flags & Situations.IN_WATER) != 0)
            into.Add(Modifiers.Water);
        if ((flags & Situations.SPECIAL) != 0)
            into.Add(Modifiers.Special);
    }

    /// <summary>Declaration order, so overlapping zones compose identically
    /// everywhere.</summary>
    public static void AppendZoneModifiers(ulong mask, MapZones zones,
        List<StatsModifier> into)
    {
        for (int i = 0; mask != 0; i++, mask >>= 1)
        {
            if ((mask & 1) != 0)
                into.Add(zones.EffectZones[i].Effects!);
        }
    }

    /// <summary>Resolves one entity stat from the first containing zone that
    /// changes it. Ignores overlaps</summary>
    public static float ResolveFirstZoneStat(Vec2 point, MapZones zones, Stat stat,
        float baseValue)
    {
        for (int i = 0; i < zones.EffectZones.Count; i++)
        {
            MapZone zone = zones.EffectZones[i];
            if (!zone.Shape.Contains(point)
                || zone.Effects == null
                || !IsChanging(zone.Effects, stat))
                continue;
            float value = baseValue;
            foreach (StatChange change in zone.Effects.Changes)
            {
                if (change.Stat == stat && change.Op == StatOp.ADD)
                    value += change.Value;
            }
            foreach (StatChange change in zone.Effects.Changes)
            {
                if (change.Stat == stat && change.Op == StatOp.MUL)
                    value *= change.Value;
            }
            return StatsPipeline.Clamp(stat, value);
        }
        return baseValue;
    }

    private static bool IsChanging(StatsModifier modifier, Stat stat)
    {
        for (int i = 0; i < modifier.Changes.Count; i++)
        {
            if (modifier.Changes[i].Stat == stat)
                return true;
        }

        return false;
    }
}
