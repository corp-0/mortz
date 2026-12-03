using System.Collections.Immutable;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Helpers;
using Mortz.Core.Systems.Movement;

namespace Mortz.Core.Systems.Combat;

[System(Stage.MOTION, typeof(GroundSystem), Predicted = true)]
internal sealed class WeaponSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return;
        CombatSnapshot combat = match.Get<CombatSetting>().Value;
        foreach ((Entity body, Ammo _, WeaponStats stats) in stage.World.QueryWithout<Dead, Ammo, WeaponStats>())
        {
            if (!stage.IsSubject(body))
                continue;
            bool isReloadPressed = false;
            ImmutableArray<WeaponOrder> orders = body.Find<WeaponOrders>()?.Orders ?? [];
            foreach (WeaponOrder order in orders)
            {
                if (order.Pressed.HasFlag(InputButtons.FIRE) && CanFire(body, order.Seq))
                {
                    Fire(stage, combat, body, order);
                    isReloadPressed = false;
                }

                if (order.Pressed.HasFlag(InputButtons.RELOAD))
                    isReloadPressed = true;
            }

            Reload(stage, body, stats, isReloadPressed);
        }
    }

    private static bool CanFire(Entity body, int seq)
    {
        if (body.Get<Ammo>().Count == 0)
            return false;
        if (body.Has<SpawnImmunity>())
            return false;
        return seq > body.Get<FireFence>().Seq;
    }

    private static void Fire(StageContext stage, CombatSnapshot combat, Entity body, WeaponOrder order)
    {
        body.Set(new Ammo(body.Get<Ammo>().Count - 1));
        body.RemoveIfPresent<ReloadTimer>();
        Entity player = body.GetTarget<Owner>();
        if (HasShell(player, order.Seq))
            return;
        (Vec2 at, Vec2 speed) = ShellFlight.Launch(body.Get<Position>().Value, body.Get<Velocity>().Value, order.Aim,
            combat);
        Entity shell = stage.World.Spawn();
        shell.Set(new ShellSeq(order.Seq));
        shell.Set(new Position(at));
        shell.Set(new Velocity(speed));
        shell.Set(new ShellFuse(stage.Tick + SimConfig.MORTAR_MAX_LIFETIME_TICKS - 1));
        shell.Relate<Shooter>(player);
        shell.Relate<Actor>(player);
    }

    private static bool HasShell(Entity player, int seq)
    {
        foreach (Entity shell in player.TargetedBy<Shooter>())
        {
            if (shell.Find<ShellSeq>()?.Value == seq)
                return true;
        }

        return false;
    }

    private static void Reload(StageContext stage, Entity body, WeaponStats stats, bool isReloadPressed)
    {
        int ammo = body.Get<Ammo>().Count;
        if (!body.TryGet(out ReloadTimer timer))
        {
            if (ammo == 0 || (isReloadPressed && ammo < stats.MaxAmmo))
                body.Set(new ReloadTimer(stage.Tick + stats.ReloadPerShellTicks));
            return;
        }

        if (timer.Until > stage.Tick)
            return;
        ammo++;
        body.Set(new Ammo(ammo));
        if (ammo < stats.MaxAmmo)
            body.Set(new ReloadTimer(stage.Tick + stats.ReloadPerShellTicks));
        else
            body.Remove<ReloadTimer>();
    }
}
