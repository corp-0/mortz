using System.Collections.Immutable;

namespace Mortz.Core.Ecs;

internal sealed class Replicator
{
    private readonly HashSet<EntityId> _live = [];
    private readonly Dictionary<EntityId, Dictionary<int, int>> _changedAt = [];
    private readonly List<EntityId> _frameIds = [];
    private readonly List<int> _frameKinds = [];

    public WorldDelta Delta(World world, Dirty dirty)
    {
        List<EntityId> entered = [];
        List<EntityId> left = [];
        foreach (EntityId id in dirty.Entities)
        {
            bool had = _live.Contains(id);
            bool exists = world[id].Exists;
            if (exists && !had)
                entered.Add(id);
            if (!exists && had)
                left.Add(id);
        }

        foreach (EntityId id in entered)
        {
            _live.Add(id);
        }

        foreach (EntityId id in left)
        {
            _live.Remove(id);
            _changedAt.Remove(id);
        }

        HashSet<EntityId> fresh = [.. entered];
        ImmutableArray<EntityChange>.Builder changes = ImmutableArray.CreateBuilder<EntityChange>();
        foreach (EntityId id in entered)
        {
            changes.Add(new Spawned(id));
        }

        foreach (EntityId id in entered)
        {
            AddWholeEntity(world[id], changes);
        }

        foreach ((EntityId id, int kindId) in dirty.Kinds)
        {
            if (!_live.Contains(id) || fresh.Contains(id))
                continue;
            if (Registry.All[kindId].To != To.BOTH)
                continue;
            MarkChanged(id, kindId, world.Tick);
        }

        if (dirty.IsTerrainReset && world.Map is not null)
        {
            changes.Add(world.CaptureTerrain());
        }
        else
        {
            changes.AddRange(dirty.Carves);
        }

        foreach (EntityId id in left)
        {
            changes.Add(new Despawned(id));
        }

        return new WorldDelta(world.Tick, changes.ToImmutable());
    }

    public StateFrame Frame(World world, int since)
    {
        ImmutableArray<EntityChange>.Builder entries = ImmutableArray.CreateBuilder<EntityChange>();
        _frameIds.Clear();
        _frameIds.AddRange(_changedAt.Keys);
        _frameIds.Sort();
        foreach (EntityId id in _frameIds)
        {
            Entity entity = world[id];
            _frameKinds.Clear();
            foreach ((int kindId, int tick) in _changedAt[id])
            {
                if (tick > since)
                    _frameKinds.Add(kindId);
            }

            _frameKinds.Sort();
            foreach (int kindId in _frameKinds)
            {
                entries.Add(ReadEntry(entity, Registry.All[kindId]));
            }
        }

        return new StateFrame(world.Tick, entries.ToImmutable());
    }

    public static WorldDelta Projection(World world)
    {
        IReadOnlyList<Entity> entities = world.Entities();
        ImmutableArray<EntityChange>.Builder changes = ImmutableArray.CreateBuilder<EntityChange>();
        foreach (Entity entity in entities)
        {
            changes.Add(new Spawned(entity.Id));
        }

        foreach (Entity entity in entities)
        {
            AddWholeEntity(entity, changes);
        }

        if (world.Map is not null)
            changes.Add(world.CaptureTerrain());
        return new WorldDelta(world.Tick, changes.ToImmutable());
    }

    private static void AddWholeEntity(Entity entity, ImmutableArray<EntityChange>.Builder changes)
    {
        foreach (PlainKind kind in Registry.Components)
        {
            if (kind.To != To.BOTH)
                continue;
            if (kind.Read(entity) is { } value)
                changes.Add(new ComponentSet(entity.Id, value));
        }

        foreach (RelationKind kind in Registry.Relations)
        {
            if (kind.To != To.BOTH)
                continue;
            ImmutableArray<EntityId> targets = ListIds(kind.Targets(entity));
            if (targets.Length > 0)
                changes.Add(new RelationsSet(entity.Id, kind.Name, targets));
        }
    }

    private static EntityChange ReadEntry(Entity entity, ComponentKind kind)
    {
        if (kind is RelationKind relation)
            return new RelationsSet(entity.Id, relation.Name, ListIds(relation.Targets(entity)));
        PlainKind plain = (PlainKind)kind;
        if (plain.Read(entity) is { } value)
            return new ComponentSet(entity.Id, value);
        return new ComponentRemoved(entity.Id, plain.Name);
    }

    private void MarkChanged(EntityId id, int kindId, int tick)
    {
        if (!_changedAt.TryGetValue(id, out Dictionary<int, int>? kinds))
        {
            kinds = [];
            _changedAt[id] = kinds;
        }

        kinds[kindId] = tick;
    }

    private static ImmutableArray<EntityId> ListIds(IReadOnlyList<Entity> targets)
    {
        ImmutableArray<EntityId>.Builder ids = ImmutableArray.CreateBuilder<EntityId>();
        foreach (Entity target in targets)
        {
            ids.Add(target.Id);
        }

        return ids.ToImmutable();
    }
}
