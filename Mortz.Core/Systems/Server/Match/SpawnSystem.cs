using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Teams;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Helpers;
using Mortz.Core.Terrain;

namespace Mortz.Core.Systems.Server.Match;

[System(Stage.SPAWN)]
internal sealed class SpawnSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return;
        ModeRulesSnapshot rules = match.Get<ModeRulesSetting>().Value;
        foreach ((Entity body, RespawnTimer respawn) in stage.World.Query<RespawnTimer>())
        {
            if (respawn.Until <= stage.Tick)
                Spawn(stage, rules, body);
        }

        foreach ((Entity body, SpawnRequested _) in stage.World.Query<SpawnRequested>())
        {
            Spawn(stage, rules, body);
        }
    }

    private static void Spawn(StageContext stage, ModeRulesSnapshot rules, Entity body)
    {
        World world = stage.World;
        Vec2 at = FindSpawn(world, rules, body);
        int lastInputSeq = body.Find<InputAck>()?.Seq ?? -1;
        body.RemoveIfPresent<SpawnRequested>();
        body.RemoveIfPresent<RespawnTimer>();
        body.RemoveIfPresent<ReloadTimer>();
        body.Set(new BodyBox());
        body.Set(new Position(at));
        body.Set(new Velocity(Vec2.Zero));
        foreach (PlainKind timer in Registry.Timers)
        {
            timer.Remove(body);
        }

        body.RemoveIfPresent<Dead>();
        body.Toggle<Grounded>(BodyShape.IsOnGround(world.Terrain!, at));
        body.Set(new JumpsLeft(body.Get<JumpStats>().TotalJumps));
        body.Set(new Coyote(0));
        body.Set(new Ammo(body.Get<WeaponStats>().MaxAmmo));
        body.Set(new Health(body.Get<VitalStats>().MaxHealth));
        body.Set(new Aim(0));
        body.Set(new HeldButtons(InputButtons.NONE));
        body.Set(new InputAck(lastInputSeq));
        int immunityTicks = rules.SpawnImmunityTicks;
        body.Set(new FireFence(lastInputSeq + immunityTicks));
        if (immunityTicks > 0)
            body.Set(new SpawnImmunity(stage.Tick + immunityTicks));
    }

    private static Vec2 FindSpawn(World world, ModeRulesSnapshot rules, Entity body)
    {
        IReadOnlyList<SpawnPoint> spawnPoints = world.SpawnPoints;
        Entity player = body.GetTarget<Owner>();
        if (spawnPoints.Count == 0)
            return FindColumnSpawn(world.Terrain!, player.Id.Value);
        Team? team = FindTeam(player);
        List<SpawnPoint> pool = ListPool(spawnPoints, rules, team);
        if (!body.TryGet(out SpawnSlot slot))
        {
            slot = new SpawnSlot(PickSlot(world, rules, team));
            body.Set(slot);
        }

        return pool[slot.Index % pool.Count].Position;
    }

    private static Team? FindTeam(Entity player)
    {
        if (player.FindTarget<Squad>() is not { } team)
            return null;
        return team.Get<TeamSide>().Value;
    }

    private static int PickSlot(World world, ModeRulesSnapshot rules, Team? team)
    {
        List<int> taken = [];
        int teammates = 0;
        foreach ((Entity other, SpawnSlot slot) in world.Query<SpawnSlot>())
        {
            taken.Add(slot.Index);
            Entity owner = other.GetTarget<Owner>();
            if (FindTeam(owner) == team)
                teammates++;
        }

        if (rules.Teams && team != null)
            return teammates;
        int index = 0;
        while (taken.Contains(index))
        {
            index++;
        }

        return index;
    }

    private static List<SpawnPoint> ListPool(IReadOnlyList<SpawnPoint> spawnPoints, ModeRulesSnapshot rules, Team? team)
    {
        if (!rules.Teams || team == null)
            return [.. spawnPoints];
        List<SpawnPoint> owned = [];
        List<SpawnPoint> neutral = [];
        foreach (SpawnPoint point in spawnPoints)
        {
            if (point.Team == team)
                owned.Add(point);
            if (point.Team == null)
                neutral.Add(point);
        }

        if (owned.Count > 0)
            return owned;
        if (neutral.Count > 0)
            return neutral;
        return [.. spawnPoints];
    }

    private static Vec2 FindColumnSpawn(TerrainMask terrain, int seed)
    {
        int margin = (int)SimConfig.PLAYER_HALF_WIDTH * 3;
        float x = margin + (int)(Math.Abs((long)seed * 193) % (terrain.Width - 2 * margin));
        for (int y = (int)SimConfig.PLAYER_HALF_HEIGHT * 2 + 1; y < terrain.Height; y++)
        {
            Vec2 feet = new(x, y);
            if (!BodyShape.IsBlocked(terrain, feet) && BodyShape.IsOnGround(terrain, feet))
                return feet;
        }

        return new Vec2(x, terrain.Height / 2f);
    }
}
