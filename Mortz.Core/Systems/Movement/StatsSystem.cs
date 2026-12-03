using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Sim.Modifiers;
using Mortz.Core.Systems.Helpers;

namespace Mortz.Core.Systems.Movement;

[System(Stage.MOTION, Predicted = true)]
internal sealed class StatsSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return;
        MatchConfigSnapshot config = new(match.Get<ModeRulesSetting>().Value, match.Get<PhysicsSetting>().Value,
            match.Get<CombatSetting>().Value);
        PlayerStats baseStats = PlayerStats.Resolve(config);
        foreach ((Entity body, Entity _) in stage.World.Relations<Owner>())
        {
            if (stage.IsSubject(body))
                Resolve(body, config, baseStats, stage.World);
        }
    }

    private static void Resolve(Entity body, MatchConfigSnapshot config, PlayerStats baseStats, World world)
    {
        IReadOnlyList<StatsModifier> modifiers = ListModifiers(body);
        ulong zoneMask = 0;
        if (body.TryGet(out Position position))
            zoneMask = DetectZones(position.Value, world.Zones);
        PlayerStats stats = baseStats;
        if (modifiers.Count > 0 || zoneMask != 0)
            stats = PlayerStatComposition.ResolveEffective(config.ToMutable(), modifiers, Situations.NONE, zoneMask,
                world.Zones);
        body.Set(new RunStats(stats.MaxRunSpeed, stats.GroundAccel, stats.GroundFriction, stats.AirAccel));
        body.Set(new FallStats(stats.Gravity, stats.MaxFallSpeed, stats.WallSlideMaxFall));
        body.Set(new JumpStats(stats.TotalJumps, stats.JumpSpeed, stats.AirJumpSpeed, stats.WallJumpSpeedY,
            stats.WallJumpKickX, stats.CoyoteBaseTicks, stats.CoyoteBonusPer100Speed, stats.CoyoteMaxTicks));
        body.Set(new DashStats(stats.DashSpeed, stats.DashCooldownTicks));
        body.Set(new RopeStats(stats.RopeSpeed, stats.RopeMaxRange, stats.RopePullAccel, stats.RopeShortenSpeed,
            stats.RopeReleaseCooldownTicks, stats.RopeMissCooldownTicks));
        body.Set(new ParryStats(stats.ParryRadius, stats.ParryWindowTicks, stats.ParryCooldownTicks));
        body.Set(new WeaponStats(stats.MaxAmmo, stats.ReloadPerShellTicks));
        body.Set(new VitalStats(stats.MaxHealth));
    }

    private static IReadOnlyList<StatsModifier> ListModifiers(Entity body)
    {
        IReadOnlyList<Entity> modifierEntities = body.TargetedBy<Bearer>();
        if (modifierEntities.Count == 0)
            return [];
        List<(ModifierId Id, StatsModifier Modifier)> found = [];
        foreach (Entity modifier in modifierEntities)
        {
            ModifierEffect effect = modifier.Get<ModifierEffect>();
            found.Add((effect.Id, new StatsModifier(effect.Id, [.. effect.Changes])));
        }

        found.Sort((a, b) => a.Id.CompareTo(b.Id));
        List<StatsModifier> modifiers = [];
        foreach ((ModifierId _, StatsModifier modifier) in found)
        {
            modifiers.Add(modifier);
        }

        return modifiers;
    }

    private static ulong DetectZones(Vec2 feet, MapZones zones)
    {
        Vec2 center = BodyShape.FindCenter(feet);
        ulong mask = 0;
        for (int i = 0; i < zones.EffectZones.Count; i++)
        {
            if (zones.EffectZones[i].Shape.Contains(center))
                mask |= 1UL << i;
        }

        return mask;
    }
}
