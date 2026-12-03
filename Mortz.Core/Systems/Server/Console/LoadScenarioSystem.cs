using System.Collections.Immutable;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Core.Systems.Server.Console;

[System(Stage.COMMAND, typeof(CheatGateSystem), typeof(SaveScenarioSystem))]
internal sealed class LoadScenarioSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity command, LoadScenario load) in stage.World.QueryWithout<Refused, LoadScenario>())
        {
            if (TryLoad(stage, load) is { } refusal)
                command.Set(new Refused(refusal));
        }
    }

    private static string? TryLoad(StageContext stage, LoadScenario load)
    {
        World world = stage.World;
        if (world.FindSingle<MatchPhase>() is not (Entity match, _))
            return "No match is running.";
        ImmutableArray<EntityChange>? loaded;
        try
        {
            loaded = stage.Scenarios.Load(load.Name.Name);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            return $"The scenario {load.Name} does not load. {exception.Message}";
        }

        if (loaded is not { } changes)
            return $"There is no scenario {load.Name}.";
        if (FindTerrain(changes) is not { } terrain)
            return $"The scenario {load.Name} has no terrain.";
        MapChoice map = match.Get<MapChoice>();
        if (terrain.MapId != map.Id || terrain.Hash != map.Hash)
            return $"The scenario {load.Name} was saved on another map.";
        if (stage.Maps.Load(map.Id) is not { } pristine)
            return $"The map {map.Id} no longer loads.";

        Dictionary<EntityId, InputAck> acks = ListInputAcks(world);
        ClearMatchEntities(world, match);
        Dictionary<EntityId, Entity> bound = Bind(world, match, changes);
        Write(world, bound, changes);
        DropOrphanBodies(world);
        RequestMissingSeats(world, acks.Keys);
        ResumeInputStreams(world, acks);
        world.RestoreTerrain(pristine, terrain);
        return null;
    }

    private static TerrainState? FindTerrain(ImmutableArray<EntityChange> changes)
    {
        foreach (EntityChange change in changes)
        {
            if (change is TerrainState terrain)
                return terrain;
        }

        return null;
    }

    private static Dictionary<EntityId, InputAck> ListInputAcks(World world)
    {
        Dictionary<EntityId, InputAck> acks = [];
        foreach ((Entity body, Entity player) in world.Relations<Owner>())
        {
            acks[player.Id] = body.Find<InputAck>() ?? new InputAck(0);
        }

        return acks;
    }

    private static void ResumeInputStreams(World world, Dictionary<EntityId, InputAck> acks)
    {
        foreach ((Entity body, Entity player) in world.Relations<Owner>())
        {
            InputAck ack = acks.GetValueOrDefault(player.Id, new InputAck(0));
            body.Set(ack);
            body.Set(new FireFence(ack.Seq));
            body.RemoveIfPresent<InputFrame>();
            body.RemoveIfPresent<InputInbox>();
            body.RemoveIfPresent<InputBacklog>();
            body.RemoveIfPresent<InputTokens>();
            body.RemoveIfPresent<WeaponOrders>();
            body.Set(new HeldButtons(InputButtons.NONE));
        }
    }

    private static void ClearMatchEntities(World world, Entity match)
    {
        foreach (Entity entity in world.Entities())
        {
            if (entity == match || entity.Has<TeamSide>() || entity.Has<PlayerName>())
                continue;
            if (entity.Has<Session>() || entity.Has<ModeOption>() || entity.Has<MapOption>())
                continue;
            if (entity.Has<AdminAttempts>())
                continue;
            if (entity.Has<Transient>() || entity.FindTarget<Issuer>() is not null)
                continue;
            entity.Despawn();
        }
    }

    private static Dictionary<EntityId, Entity> Bind(World world, Entity match,
        ImmutableArray<EntityChange> changes)
    {
        HashSet<EntityId> savedPlayers = [];
        Dictionary<EntityId, TeamSide> savedTeams = [];
        HashSet<EntityId> savedMatches = [];
        foreach (EntityChange change in changes)
        {
            if (change is not ComponentSet set)
                continue;
            if (set.Value is ComponentValue<PlayerName>)
                savedPlayers.Add(set.Entity);
            if (set.Value is ComponentValue<TeamSide> side)
                savedTeams[set.Entity] = side.Value;
            if (set.Value is ComponentValue<MatchPhase>)
                savedMatches.Add(set.Entity);
        }

        Dictionary<EntityId, Entity> bound = [];
        List<EntityId> seats = [.. savedPlayers];
        seats.Sort();
        IReadOnlyList<(Entity Entity, PlayerName A)> players = world.Query<PlayerName>();
        for (int i = 0; i < seats.Count && i < players.Count; i++)
        {
            bound[seats[i]] = players[i].Entity;
        }

        foreach ((EntityId saved, TeamSide side) in savedTeams)
        {
            foreach ((Entity team, TeamSide live) in world.Query<TeamSide>())
            {
                if (live == side)
                    bound[saved] = team;
            }
        }

        foreach (EntityId saved in savedMatches)
        {
            bound[saved] = match;
        }

        foreach (EntityChange change in changes)
        {
            if (change is not Spawned spawned)
                continue;
            if (savedPlayers.Contains(spawned.Entity) || savedTeams.ContainsKey(spawned.Entity))
                continue;
            if (savedMatches.Contains(spawned.Entity))
                continue;
            bound[spawned.Entity] = world.Spawn();
        }

        foreach (Entity kept in UniqueValues(bound))
        {
            if (kept == match || kept.Has<TeamSide>())
                ClearState(kept);
        }

        return bound;
    }

    private static List<Entity> UniqueValues(Dictionary<EntityId, Entity> bound)
    {
        List<Entity> unique = [];
        foreach (Entity entity in bound.Values)
        {
            if (!unique.Contains(entity))
                unique.Add(entity);
        }

        return unique;
    }

    private static void ClearState(Entity kept)
    {
        foreach (PlainKind kind in Registry.Components)
        {
            if (kind == Registry.Of<MatchPhase>() || kind == Registry.Of<TeamSide>())
                continue;
            if (kind.To == To.LOCAL)
                continue;
            kind.Remove(kept);
        }

        foreach (RelationKind kind in Registry.Relations)
        {
            kind.Replace(kept, []);
        }
    }

    private static void Write(World world, Dictionary<EntityId, Entity> bound, ImmutableArray<EntityChange> changes)
    {
        foreach (EntityChange change in changes)
        {
            if (change is not ComponentSet set)
                continue;
            if (!bound.TryGetValue(set.Entity, out Entity entity))
                continue;
            if (entity.Has<PlayerName>())
                continue;
            if (set.Value is ComponentValue<MatchPhase> or ComponentValue<TeamSide>)
                continue;
            ComponentJson.ShiftTicks(set.Value, world.Tick).WriteTo(entity);
        }

        foreach (EntityChange change in changes)
        {
            if (change is not RelationsSet relations)
                continue;
            if (!bound.TryGetValue(relations.Entity, out Entity entity))
                continue;
            if (entity.Has<PlayerName>())
                continue;
            List<EntityId> targets = [];
            foreach (EntityId target in relations.Targets)
            {
                if (bound.TryGetValue(target, out Entity live))
                    targets.Add(live.Id);
            }

            if (ComponentNames.Find(relations.Kind) is RelationKind kind)
                kind.Replace(entity, targets);
        }
    }

    private static void DropOrphanBodies(World world)
    {
        foreach ((Entity body, Health _) in world.Query<Health>())
        {
            if (body.FindTarget<Owner>() is not null)
                continue;
            foreach (Entity modifier in body.TargetedBy<Bearer>())
            {
                modifier.Despawn();
            }

            body.Despawn();
        }
    }

    private static void RequestMissingSeats(World world, IEnumerable<EntityId> seatedIds)
    {
        HashSet<EntityId> seated = [.. seatedIds];
        foreach ((Entity player, PlayerName _) in world.Query<PlayerName>())
        {
            if (!seated.Contains(player.Id) || player.Body is not null)
                continue;
            player.Set(new SeatRequested());
        }
    }
}
