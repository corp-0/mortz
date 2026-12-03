using Mortz.Core.Sim;
using Mortz.Core.Sim.Modifiers;
using Mortz.Core.Terrain;
using FennecsEntity = fennecs.Entity;

namespace Mortz.Core.Ecs;

public sealed class World : IDisposable
{
    private const int ARCHETYPE_SWEEP_INTERVAL = 60;

    private readonly fennecs.World _world = new();
    private readonly Dictionary<EntityId, FennecsEntity> _entities = [];
    private readonly List<EntityId>[] _holders = CreateHolders();
    private readonly Dictionary<Type, object> _buffers = [];
    private readonly Dictionary<Type, Dictionary<EntityId, List<EntityId>>> _outgoing = [];
    private readonly Dictionary<Type, Dictionary<EntityId, List<EntityId>>> _incoming = [];
    private readonly List<Action> _journal = [];
    private readonly Dictionary<EntityId, HashSet<int>> _dirty = [];
    private readonly HashSet<EntityId> _absentBefore = [];
    private readonly Stack<HashSet<int>> _spareKindSets = [];
    private readonly List<TerrainCarved> _carves = [];
    private readonly List<TerrainCarved> _touchedTerrain = [];
    private readonly Stack<TrialStart> _trials = [];
    private List<TerrainCarve>? _carveLog = [];
    private bool _isTerrainReset;
    private int _highest;
    private int _lowestLocal;
    private int _journalStart;
    private bool _applying;
    private bool _predicting;
    private int _rewindsSinceSweep;

    static World()
    {
        AssignTypeIdsOnOneThread();
    }

    internal World(bool isReplica = false)
    {
        IsReplica = isReplica;
    }

    public bool IsReplica { get; }

    public int Tick { get; internal set; }

    public Entity this[EntityId id] => new(this, id);

    public MapSnapshot? Map { get; private set; }

    public TerrainMask? Terrain { get; private set; }

    public MapZones Zones { get; private set; } = MapZones.None;

    internal IReadOnlyList<SpawnPoint> SpawnPoints { get; private set; } = [];

    internal int JournalMark => _journalStart + _journal.Count;

    private bool IsJournaling => _trials.Count > 0;

    public IReadOnlyList<Entity> Entities()
    {
        List<EntityId> ids = new(_entities.Keys);
        ids.Sort();
        return ToEntities(ids);
    }

    public IReadOnlyList<(Entity Entity, T1 A)> Query<T1>() where T1 : struct
    {
        List<EntityId> holders = _holders[Registry.Of<T1>().Id];
        if (holders.Count == 0)
            return [];
        (Entity, T1)[] rows = new (Entity, T1)[holders.Count];
        for (int i = 0; i < holders.Count; i++)
        {
            EntityId id = holders[i];
            rows[i] = (this[id], _entities[id].Ref<T1>());
        }

        return rows;
    }

    public IReadOnlyList<(Entity Entity, T1 A, T2 B)> Query<T1, T2>() where T1 : struct where T2 : struct
    {
        ReadOnlySpan<ComponentKind> kinds = [Registry.Of<T1>(), Registry.Of<T2>()];
        List<(Entity, T1, T2)> rows = RentBuffer<(Entity, T1, T2)>();
        foreach (EntityId id in FindFewestHolders(kinds))
        {
            if (!IsHolderOfAll(id, kinds))
                continue;
            FennecsEntity entity = _entities[id];
            rows.Add((this[id], entity.Ref<T1>(), entity.Ref<T2>()));
        }

        return rows.ToArray();
    }

    public IReadOnlyList<(Entity Entity, T1 A, T2 B, T3 C)> Query<T1, T2, T3>()
        where T1 : struct where T2 : struct where T3 : struct
    {
        ReadOnlySpan<ComponentKind> kinds = [Registry.Of<T1>(), Registry.Of<T2>(), Registry.Of<T3>()];
        List<(Entity, T1, T2, T3)> rows = RentBuffer<(Entity, T1, T2, T3)>();
        foreach (EntityId id in FindFewestHolders(kinds))
        {
            if (!IsHolderOfAll(id, kinds))
                continue;
            FennecsEntity entity = _entities[id];
            rows.Add((this[id], entity.Ref<T1>(), entity.Ref<T2>(), entity.Ref<T3>()));
        }

        return rows.ToArray();
    }

    public IReadOnlyList<(Entity Entity, T1 A, T2 B, T3 C, T4 D)> Query<T1, T2, T3, T4>()
        where T1 : struct where T2 : struct where T3 : struct where T4 : struct
    {
        ReadOnlySpan<ComponentKind> kinds =
            [Registry.Of<T1>(), Registry.Of<T2>(), Registry.Of<T3>(), Registry.Of<T4>()];
        List<(Entity, T1, T2, T3, T4)> rows = RentBuffer<(Entity, T1, T2, T3, T4)>();
        foreach (EntityId id in FindFewestHolders(kinds))
        {
            if (!IsHolderOfAll(id, kinds))
                continue;
            FennecsEntity entity = _entities[id];
            rows.Add((this[id], entity.Ref<T1>(), entity.Ref<T2>(), entity.Ref<T3>(), entity.Ref<T4>()));
        }

        return rows.ToArray();
    }

    public IReadOnlyList<(Entity Entity, T1 A)> QueryWithout<TExcluded, T1>()
        where TExcluded : struct where T1 : struct
    {
        List<EntityId> excluded = _holders[Registry.Of<TExcluded>().Id];
        List<(Entity, T1)> rows = RentBuffer<(Entity, T1)>();
        foreach (EntityId id in _holders[Registry.Of<T1>().Id])
        {
            if (excluded.BinarySearch(id) >= 0)
                continue;
            rows.Add((this[id], _entities[id].Ref<T1>()));
        }

        return rows.ToArray();
    }

    public IReadOnlyList<(Entity Entity, T1 A, T2 B)> QueryWithout<TExcluded, T1, T2>()
        where TExcluded : struct where T1 : struct where T2 : struct
    {
        List<EntityId> excluded = _holders[Registry.Of<TExcluded>().Id];
        ReadOnlySpan<ComponentKind> kinds = [Registry.Of<T1>(), Registry.Of<T2>()];
        List<(Entity, T1, T2)> rows = RentBuffer<(Entity, T1, T2)>();
        foreach (EntityId id in FindFewestHolders(kinds))
        {
            if (excluded.BinarySearch(id) >= 0)
                continue;
            if (!IsHolderOfAll(id, kinds))
                continue;
            FennecsEntity entity = _entities[id];
            rows.Add((this[id], entity.Ref<T1>(), entity.Ref<T2>()));
        }

        return rows.ToArray();
    }

    public IReadOnlyList<(Entity Entity, T1 A, T2 B, T3 C)> QueryWithout<TExcluded, T1, T2, T3>()
        where TExcluded : struct where T1 : struct where T2 : struct where T3 : struct
    {
        List<EntityId> excluded = _holders[Registry.Of<TExcluded>().Id];
        ReadOnlySpan<ComponentKind> kinds = [Registry.Of<T1>(), Registry.Of<T2>(), Registry.Of<T3>()];
        List<(Entity, T1, T2, T3)> rows = RentBuffer<(Entity, T1, T2, T3)>();
        foreach (EntityId id in FindFewestHolders(kinds))
        {
            if (excluded.BinarySearch(id) >= 0)
                continue;
            if (!IsHolderOfAll(id, kinds))
                continue;
            FennecsEntity entity = _entities[id];
            rows.Add((this[id], entity.Ref<T1>(), entity.Ref<T2>(), entity.Ref<T3>()));
        }

        return rows.ToArray();
    }

    public (Entity Entity, T Component)? FindSingle<T>() where T : struct
    {
        List<EntityId> holders = _holders[Registry.Of<T>().Id];
        if (holders.Count == 0)
            return null;
        if (holders.Count > 1)
            throw new InvalidOperationException($"{typeof(T).Name} is on {holders.Count} entities, not one.");
        EntityId id = holders[0];
        return (this[id], _entities[id].Ref<T>());
    }

    public (Entity Entity, T Component) GetSingle<T>() where T : struct =>
        FindSingle<T>() ?? throw new InvalidOperationException($"No entity has {typeof(T).Name}.");

    public IReadOnlyList<(Entity Entity, Entity Target)> Relations<TRelation>() where TRelation : struct, IRelation
    {
        if (!_outgoing.TryGetValue(typeof(TRelation), out Dictionary<EntityId, List<EntityId>>? outgoing))
            return [];
        List<(EntityId, EntityId)> links = RentBuffer<(EntityId, EntityId)>();
        foreach ((EntityId id, List<EntityId> targets) in outgoing)
        {
            foreach (EntityId target in targets)
            {
                links.Add((id, target));
            }
        }

        links.Sort();
        (Entity, Entity)[] result = new (Entity, Entity)[links.Count];
        for (int i = 0; i < links.Count; i++)
        {
            (EntityId id, EntityId target) = links[i];
            result[i] = (this[id], this[target]);
        }

        return result;
    }

    public void Dispose() => _world.Dispose();

    internal Entity Spawn()
    {
        if (IsReplica && !_applying)
            return SpawnLocal();
        EntityId id = new(_highest + 1);
        Spawn(id);
        return this[id];
    }

    internal void Apply(WorldDelta delta, IMapSource maps)
    {
        RefuseDuringTrial();
        _applying = true;
        try
        {
            Apply(delta.Changes, maps);
        }
        finally
        {
            _applying = false;
        }

        TrimJournal(JournalMark);
    }

    internal bool ApplyFrame(StateFrame frame)
    {
        RefuseDuringTrial();
        bool isComplete = true;
        _applying = true;
        try
        {
            foreach (EntityChange entry in frame.Entries)
            {
                if (!ApplyEntry(entry))
                    isComplete = false;
            }
        }
        finally
        {
            _applying = false;
        }

        TrimJournal(JournalMark);
        return isComplete;
    }

    internal void LoadMap(MapSnapshot map)
    {
        RefuseOnReplica(null, null);
        MapSnapshot? mapBefore = Map;
        TerrainMask? terrainBefore = Terrain;
        MapZones zonesBefore = Zones;
        IReadOnlyList<SpawnPoint> spawnPointsBefore = SpawnPoints;
        List<TerrainCarve>? logBefore = _carveLog;
        TerrainMask terrain = map.BuildMask();
        _isTerrainReset = true;
        _carves.Clear();
        Record(
            undo: () =>
            {
                Map = mapBefore;
                Terrain = terrainBefore;
                Zones = zonesBefore;
                SpawnPoints = spawnPointsBefore;
                _carveLog = logBefore;
            },
            redo: () =>
            {
                Map = map;
                Terrain = terrain;
                Zones = map.Zones;
                SpawnPoints = map.SpawnPoints;
                _carveLog = [];
            });
    }

    internal TerrainState CaptureTerrain()
    {
        MapSnapshot map = Map ?? throw new InvalidOperationException("No map is loaded.");
        TerrainMask terrain = Terrain!;
        if (_carveLog is null)
            return new TerrainState(map.MapId, map.Hash, TerrainSyncEncoding.REMOVED_BITMAP, [.. terrain.SerializeRemoved()]);
        TerrainSyncPayload payload = TerrainSync.Build(terrain, _carveLog);
        return new TerrainState(map.MapId, map.Hash, payload.Encoding, [.. payload.Data]);
    }

    internal void RestoreTerrain(MapSnapshot pristine, TerrainState state)
    {
        if (pristine.MapId != state.MapId || pristine.Hash != state.Hash)
            throw new InvalidOperationException($"The terrain belongs to map {state.MapId}, not {pristine.MapId}.");
        LoadMap(pristine);
        byte[] data = [.. state.Data];
        if (state.Encoding == TerrainSyncEncoding.CARVE_LOG)
        {
            foreach (TerrainCarve carve in TerrainSync.ReadCarves(data))
            {
                Carve(carve.X, carve.Y, carve.Radius);
            }

            _carves.Clear();
            return;
        }

        TerrainMask terrain = Terrain!;
        List<(int X, int Y)> removed = [];
        TerrainSync.Apply(terrain, state.Encoding, data, (x, y) => removed.Add((x, y)));
        List<TerrainCarve>? logBefore = _carveLog;
        _carveLog = null;
        Journal(() =>
        {
            foreach ((int x, int y) in removed)
            {
                terrain.RestoreDestructible(x, y);
            }

            _carveLog = logBefore;
        });
    }

    internal void Carve(int x, int y, int radius)
    {
        RefuseOnReplica(null, null);
        TerrainMask terrain = Terrain ?? throw new InvalidOperationException("No terrain is loaded.");
        List<(int X, int Y)> removed = terrain.CarveCircle(x, y, radius);
        TerrainCarved carve = new(x, y, radius);
        _carves.Add(carve);
        TouchTerrain(carve);
        List<TerrainCarve>? log = _carveLog;
        log?.Add(new TerrainCarve((short)x, (short)y, (byte)radius));
        Journal(() =>
        {
            foreach ((int pixelX, int pixelY) in removed)
            {
                terrain.RestoreDestructible(pixelX, pixelY);
            }

            TouchTerrain(carve);

            log?.RemoveAt(log.Count - 1);
            int pending = _carves.LastIndexOf(carve);
            if (pending >= 0)
                _carves.RemoveAt(pending);
        });
    }

    internal IReadOnlyList<TerrainCarved> TakeTouchedTerrain()
    {
        if (_touchedTerrain.Count == 0)
            return [];
        List<TerrainCarved> touched = [.. _touchedTerrain];
        _touchedTerrain.Clear();
        return touched;
    }

    internal bool Exists(EntityId id) => _entities.ContainsKey(id);

    internal bool Has<T>(EntityId id) where T : struct =>
        _entities.TryGetValue(id, out FennecsEntity entity) && entity.Has<T>();

    internal T Get<T>(EntityId id) where T : struct => Require(id).Ref<T>();

    internal bool TryGet<T>(EntityId id, out T component) where T : struct
    {
        component = default;
        if (!_entities.TryGetValue(id, out FennecsEntity entity))
            return false;
        if (!entity.Has<T>())
            return false;
        component = entity.Ref<T>();
        return true;
    }

    internal IReadOnlyList<Entity> Targets<TRelation>(EntityId id) where TRelation : struct, IRelation
    {
        if (FindIndexed<TRelation>(_outgoing, id) is not { } targets)
            return [];
        return ToEntities(targets);
    }

    internal IReadOnlyList<Entity> TargetedBy<TRelation>(EntityId id) where TRelation : struct, IRelation
    {
        if (FindIndexed<TRelation>(_incoming, id) is not { } targeters)
            return [];
        return ToEntities(targeters);
    }

    internal Entity? FindTarget<TRelation>(EntityId id) where TRelation : struct, IRelation
    {
        if (FindIndexed<TRelation>(_outgoing, id) is not { } targets)
            return null;
        return this[targets[0]];
    }

    internal Entity? FindTargetedBy<TRelation>(EntityId id) where TRelation : struct, IRelation
    {
        if (FindIndexed<TRelation>(_incoming, id) is not { } targeters)
            return null;
        return this[targeters[0]];
    }

    internal bool Relates<TRelation>(EntityId id, EntityId target) where TRelation : struct, IRelation
    {
        if (FindIndexed<TRelation>(_outgoing, id) is not { } targets)
            return false;
        return targets.BinarySearch(target) >= 0;
    }

    internal void Spawn(EntityId id)
    {
        RefuseOnReplica(null, null);
        if (_entities.ContainsKey(id))
            throw new InvalidOperationException($"Entity {id} already exists.");
        int highestBefore = _highest;
        int highestAfter = Math.Max(highestBefore, id.Value);
        if (id.Value <= 0)
            throw new InvalidOperationException($"Entity {id} is not a server id.");
        Record(
            undo: () =>
            {
                SpawnedRaw(id, exists: false);
                _highest = highestBefore;
            },
            redo: () =>
            {
                SpawnedRaw(id, exists: true);
                _highest = highestAfter;
            });
    }

    internal void Despawn(EntityId id)
    {
        RefuseOnReplica(id, null);
        Require(id);
        ClearEntity clear = new(this, id);
        foreach (RelationKind kind in Registry.Relations)
        {
            kind.Accept(clear);
        }

        foreach (PlainKind kind in Registry.Components)
        {
            kind.Accept(clear);
        }

        Record(() => SpawnedRaw(id, exists: true), () => SpawnedRaw(id, exists: false));
    }

    internal void Set<T>(EntityId id, T component) where T : struct
    {
        RefuseOnReplica(id, Registry.Of<T>());
        FennecsEntity entity = Require(id);
        if (!entity.Has<T>())
        {
            SetRaw(id, component);
            if (IsJournaling)
                JournalRemoval<T>(id);
            return;
        }

        T before = entity.Ref<T>();
        PlainKind<T> kind = (PlainKind<T>)Registry.Of<T>();
        if (kind.AreEqual(before, component))
            return;
        SetRaw(id, component);
        if (IsJournaling)
            JournalValue(id, before);
    }

    internal void Remove<T>(EntityId id) where T : struct
    {
        RefuseOnReplica(id, Registry.Of<T>());
        T before = Require(id).Ref<T>();
        RemoveRaw<T>(id);
        if (IsJournaling)
            JournalValue(id, before);
    }

    internal void Relate<TRelation>(EntityId id, EntityId target) where TRelation : struct, IRelation
    {
        RefuseOnReplica(id, Registry.Of<TRelation>());
        Require(id);
        Require(target);
        if (Relates<TRelation>(id, target))
            return;
        RelateRaw<TRelation>(id, target);
        if (IsJournaling)
            JournalUnrelate<TRelation>(id, target);
    }

    internal void Unrelate<TRelation>(EntityId id, EntityId target) where TRelation : struct, IRelation
    {
        RefuseOnReplica(id, Registry.Of<TRelation>());
        Require(id);
        if (!Relates<TRelation>(id, target))
            return;
        UnrelateRaw<TRelation>(id, target);
        if (IsJournaling)
            JournalRelate<TRelation>(id, target);
    }

    internal void RewindTo(int mark)
    {
        if (mark < _journalStart)
            throw new InvalidOperationException($"Journal mark {mark} was trimmed (starts at {_journalStart}).");
        int start = mark - _journalStart;
        for (int i = _journal.Count - 1; i >= start; i--)
        {
            _journal[i]();
        }

        _journal.RemoveRange(start, _journal.Count - start);
        SweepEmptyArchetypes();
    }

    internal void Predict(Action step)
    {
        if (_trials.Count == 0)
            throw new InvalidOperationException("Prediction runs inside a trial.");
        _predicting = true;
        try
        {
            step();
        }
        finally
        {
            _predicting = false;
        }
    }

    internal WorldTrial BeginTrial()
    {
        _trials.Push(new TrialStart(JournalMark, _highest, CopyDirty(), [.. _absentBefore], [.. _carves],
            _isTerrainReset));
        return new WorldTrial(this, _trials.Count);
    }

    internal void UndoTrial(int depth)
    {
        if (_trials.Count == 0)
            throw new InvalidOperationException("No trial is open on this world.");
        if (_trials.Count != depth)
            throw new InvalidOperationException("Only the innermost trial can be undone.");
        TrialStart trial = _trials.Pop();
        RewindTo(trial.Mark);
        _highest = trial.Highest;
        if (!IsReplica)
            RestoreDirty(trial);
        _carves.Clear();
        _carves.AddRange(trial.Carves);
        _isTerrainReset = trial.IsTerrainReset;
    }

    internal void KeepTrial(int depth)
    {
        if (_trials.Count != depth)
            throw new InvalidOperationException("Only the innermost trial can be kept.");
        _trials.Pop();
    }

    internal void TrimJournal(int keepFrom)
    {
        if (_trials.Count > 0)
            throw new InvalidOperationException("Cannot trim the journal while a trial is open.");
        int drop = Math.Min(keepFrom, JournalMark) - _journalStart;
        if (drop <= 0)
            return;
        _journal.RemoveRange(0, drop);
        _journalStart += drop;
    }

    internal Dirty TakeDirty()
    {
        List<EntityId> entities = new(_dirty.Keys);
        entities.Sort();
        List<(EntityId Entity, int Kind)> kinds = [];
        List<int> ofEntity = RentBuffer<int>();
        foreach (EntityId entity in entities)
        {
            ofEntity.Clear();
            ofEntity.AddRange(_dirty[entity]);
            ofEntity.Sort();
            foreach (int kind in ofEntity)
            {
                kinds.Add((entity, kind));
            }
        }

        List<EntityId> spawns = [];
        foreach (EntityId entity in entities)
        {
            if (_absentBefore.Contains(entity) && Exists(entity))
                spawns.Add(entity);
        }

        List<TerrainCarved> carves = [.. _carves];
        bool isTerrainReset = _isTerrainReset;
        ReleaseDirty();
        _carves.Clear();
        _isTerrainReset = false;
        return new Dirty(entities, kinds, spawns, carves, isTerrainReset);
    }

    private void Apply(IReadOnlyList<EntityChange> changes, IMapSource maps)
    {
        foreach (EntityChange change in changes)
        {
            if (change is Spawned spawned)
                Spawn(spawned.Entity);
        }

        foreach (EntityChange change in changes)
        {
            if (change is not ComponentSet set)
                continue;
            RefuseLocal(set.Value.Kind());
            set.Value.WriteTo(this[set.Entity]);
        }

        foreach (EntityChange change in changes)
        {
            if (change is RelationsSet relations)
                RelationKindNamed(relations.Kind).Replace(this[relations.Entity], relations.Targets);
        }

        foreach (EntityChange change in changes)
        {
            if (change is not ComponentRemoved removed)
                continue;
            PlainKind kind = PlainKindNamed(removed.Kind);
            RefuseLocal(kind);
            kind.Remove(this[removed.Entity]);
        }

        foreach (EntityChange change in changes)
        {
            if (change is not TerrainState terrain)
                continue;
            MapSnapshot pristine = maps.Load(terrain.MapId) ??
                                   throw new InvalidOperationException($"The map {terrain.MapId} does not load.");
            RestoreTerrain(pristine, terrain);
        }

        foreach (EntityChange change in changes)
        {
            if (change is TerrainCarved carved)
                Carve(carved.X, carved.Y, carved.Radius);
        }

        foreach (EntityChange change in changes)
        {
            if (change is Despawned despawned)
                Despawn(despawned.Entity);
        }
    }

    private bool ApplyEntry(EntityChange entry)
    {
        EntityId id = entry switch
        {
            ComponentSet set => set.Entity,
            ComponentRemoved removed => removed.Entity,
            RelationsSet relations => relations.Entity,
            _ => throw new InvalidDataException($"A state frame carries {entry.GetType().Name}."),
        };
        if (!Exists(id))
            return id.Value <= _highest;
        switch (entry)
        {
            case ComponentSet set:
                RefuseLocal(set.Value.Kind());
                set.Value.WriteTo(this[id]);
                return true;
            case ComponentRemoved removed:
                PlainKind kind = PlainKindNamed(removed.Kind);
                RefuseLocal(kind);
                kind.Remove(this[id]);
                return true;
            case RelationsSet relations:
                List<EntityId> known = [];
                bool isComplete = true;
                foreach (EntityId target in relations.Targets)
                {
                    if (Exists(target))
                        known.Add(target);
                    else if (target.Value > _highest)
                        isComplete = false;
                }

                RelationKindNamed(relations.Kind).Replace(this[id], known);
                return isComplete;
            default:
                return true;
        }
    }

    private void TouchTerrain(TerrainCarved carve)
    {
        if (IsReplica)
            _touchedTerrain.Add(carve);
    }

    private Entity SpawnLocal()
    {
        EntityId id = new(_lowestLocal - 1);
        int lowestBefore = _lowestLocal;
        _lowestLocal = id.Value;
        Record(
            undo: () =>
            {
                SpawnedRaw(id, exists: false);
                _lowestLocal = lowestBefore;
            },
            redo: () => SpawnedRaw(id, exists: true));
        return this[id];
    }

    private void RefuseOnReplica(EntityId? id, ComponentKind? kind)
    {
        if (!IsReplica || _applying || _predicting)
            return;
        if (id is { Value: < 0 })
            return;
        if (kind is { To: To.LOCAL })
            return;
        string what = kind?.Name ?? "spawns, despawns and carves";
        throw new InvalidOperationException($"A replica takes {what} from the server only.");
    }

    private void RefuseDuringTrial()
    {
        if (_trials.Count > 0)
            throw new InvalidOperationException("Server data lands only after the trial is undone.");
    }

    private static void RefuseLocal(ComponentKind kind)
    {
        if (kind.To == To.LOCAL)
            throw new InvalidOperationException($"A delta carries the local component {kind.Name}.");
    }

    private static RelationKind RelationKindNamed(string name)
    {
        if (ComponentNames.Find(name) is RelationKind kind)
            return kind;
        throw new InvalidOperationException($"{name} is not a relation.");
    }

    private static PlainKind PlainKindNamed(string name)
    {
        if (ComponentNames.Find(name) is PlainKind kind)
            return kind;
        throw new InvalidOperationException($"{name} is a relation.");
    }

    private IReadOnlyList<Entity> ToEntities(List<EntityId> ids)
    {
        Entity[] entities = new Entity[ids.Count];
        for (int i = 0; i < ids.Count; i++)
        {
            entities[i] = this[ids[i]];
        }

        return entities;
    }

    private static void AssignTypeIdsOnOneThread()
    {
        using fennecs.World scratch = new();
        FennecsEntity probe = scratch.Spawn();
        probe.Has<EntityId>();
        AssignTypeId assign = new(probe);
        foreach (PlainKind kind in Registry.Components)
        {
            kind.Accept(assign);
        }
    }

    private static List<EntityId>[] CreateHolders()
    {
        List<EntityId>[] holders = new List<EntityId>[Registry.All.Length];
        for (int i = 0; i < holders.Length; i++)
        {
            holders[i] = [];
        }

        return holders;
    }

    private List<TItem> RentBuffer<TItem>()
    {
        if (!_buffers.TryGetValue(typeof(TItem), out object? buffer))
        {
            buffer = new List<TItem>();
            _buffers[typeof(TItem)] = buffer;
        }

        List<TItem> items = (List<TItem>)buffer;
        items.Clear();
        return items;
    }

    private static List<EntityId>? FindIndexed<TRelation>(
        Dictionary<Type, Dictionary<EntityId, List<EntityId>>> index, EntityId key) where TRelation : struct, IRelation
    {
        if (!index.TryGetValue(typeof(TRelation), out Dictionary<EntityId, List<EntityId>>? byKey))
            return null;
        return byKey.GetValueOrDefault(key);
    }

    private Dictionary<EntityId, HashSet<int>> CopyDirty()
    {
        Dictionary<EntityId, HashSet<int>> copy = [];
        foreach ((EntityId id, HashSet<int> kinds) in _dirty)
        {
            copy[id] = [.. kinds];
        }

        return copy;
    }

    private void SweepEmptyArchetypes()
    {
        _rewindsSinceSweep++;
        if (_rewindsSinceSweep < ARCHETYPE_SWEEP_INTERVAL)
            return;
        _rewindsSinceSweep = 0;
        _world.GC();
    }

    private void Record(Action undo, Action redo)
    {
        redo();
        Journal(undo);
    }

    private void Journal(Action undo)
    {
        if (IsJournaling)
            _journal.Add(undo);
    }

    private void JournalValue<T>(EntityId id, T before) where T : struct => _journal.Add(() => SetRaw(id, before));

    private void JournalRemoval<T>(EntityId id) where T : struct => _journal.Add(() => RemoveRaw<T>(id));

    private void JournalRelate<TRelation>(EntityId id, EntityId target) where TRelation : struct, IRelation =>
        _journal.Add(() => RelateRaw<TRelation>(id, target));

    private void JournalUnrelate<TRelation>(EntityId id, EntityId target) where TRelation : struct, IRelation =>
        _journal.Add(() => UnrelateRaw<TRelation>(id, target));

    private void SpawnedRaw(EntityId id, bool exists)
    {
        MarkEntity(id);
        if (exists)
        {
            _entities[id] = _world.Spawn().Add(id);
            return;
        }

        Require(id).Despawn();
        _entities.Remove(id);
    }

    private void SetRaw<T>(EntityId id, T component) where T : struct
    {
        ComponentKind kind = Registry.Of<T>();
        Mark(id, kind);
        FennecsEntity entity = Require(id);
        if (entity.Has<T>())
        {
            entity.Ref<T>() = component;
            return;
        }

        entity.Add(component);
        List<EntityId> holders = _holders[kind.Id];
        holders.Insert(~holders.BinarySearch(id), id);
    }

    private void RemoveRaw<T>(EntityId id) where T : struct
    {
        ComponentKind kind = Registry.Of<T>();
        Mark(id, kind);
        Require(id).Remove<T>();
        List<EntityId> holders = _holders[kind.Id];
        holders.RemoveAt(holders.BinarySearch(id));
    }

    private List<EntityId> FindFewestHolders(ReadOnlySpan<ComponentKind> kinds)
    {
        List<EntityId> fewest = _holders[kinds[0].Id];
        foreach (ComponentKind kind in kinds)
        {
            List<EntityId> holders = _holders[kind.Id];
            if (holders.Count < fewest.Count)
                fewest = holders;
        }

        return fewest;
    }

    private bool IsHolderOfAll(EntityId id, ReadOnlySpan<ComponentKind> kinds)
    {
        foreach (ComponentKind kind in kinds)
        {
            if (_holders[kind.Id].BinarySearch(id) < 0)
                return false;
        }

        return true;
    }

    private void RelateRaw<TRelation>(EntityId id, EntityId target) where TRelation : struct, IRelation
    {
        Mark(id, Registry.Of<TRelation>());
        AddToIndex<TRelation>(_outgoing, id, target);
        AddToIndex<TRelation>(_incoming, target, id);
    }

    private void UnrelateRaw<TRelation>(EntityId id, EntityId target) where TRelation : struct, IRelation
    {
        Mark(id, Registry.Of<TRelation>());
        RemoveFromIndex<TRelation>(_outgoing, id, target);
        RemoveFromIndex<TRelation>(_incoming, target, id);
    }

    private static void AddToIndex<TRelation>(Dictionary<Type, Dictionary<EntityId, List<EntityId>>> index,
        EntityId key, EntityId value) where TRelation : struct, IRelation
    {
        if (!index.TryGetValue(typeof(TRelation), out Dictionary<EntityId, List<EntityId>>? byKey))
        {
            byKey = [];
            index[typeof(TRelation)] = byKey;
        }

        if (!byKey.TryGetValue(key, out List<EntityId>? values))
        {
            values = [];
            byKey[key] = values;
        }

        int at = values.BinarySearch(value);
        if (at < 0)
            values.Insert(~at, value);
    }

    private static void RemoveFromIndex<TRelation>(Dictionary<Type, Dictionary<EntityId, List<EntityId>>> index,
        EntityId key, EntityId value) where TRelation : struct, IRelation
    {
        if (!index.TryGetValue(typeof(TRelation), out Dictionary<EntityId, List<EntityId>>? byKey))
            return;
        if (!byKey.TryGetValue(key, out List<EntityId>? values))
            return;
        int at = values.BinarySearch(value);
        if (at >= 0)
            values.RemoveAt(at);
        if (values.Count == 0)
            byKey.Remove(key);
    }

    private void MarkEntity(EntityId id)
    {
        if (_dirty.ContainsKey(id))
            return;
        if (!_spareKindSets.TryPop(out HashSet<int>? kinds))
            kinds = [];
        _dirty[id] = kinds;
        if (!Exists(id))
            _absentBefore.Add(id);
    }

    private void RestoreDirty(TrialStart trial)
    {
        ReleaseDirty();
        foreach ((EntityId id, HashSet<int> kinds) in trial.Dirty)
        {
            _dirty[id] = kinds;
        }

        _absentBefore.UnionWith(trial.AbsentBefore);
    }

    private void ReleaseDirty()
    {
        foreach (HashSet<int> kinds in _dirty.Values)
        {
            kinds.Clear();
            _spareKindSets.Push(kinds);
        }

        _dirty.Clear();
        _absentBefore.Clear();
    }

    private void Mark(EntityId id, ComponentKind kind)
    {
        MarkEntity(id);
        _dirty[id].Add(kind.Id);
    }

    private FennecsEntity Require(EntityId id)
    {
        if (_entities.TryGetValue(id, out FennecsEntity entity))
            return entity;
        throw new KeyNotFoundException($"No entity {id}.");
    }

    private sealed record TrialStart(
        int Mark,
        int Highest,
        Dictionary<EntityId, HashSet<int>> Dirty,
        HashSet<EntityId> AbsentBefore,
        List<TerrainCarved> Carves,
        bool IsTerrainReset);

    private sealed class AssignTypeId(FennecsEntity probe) : IKindVisitor
    {
        public void Visit<T>(PlainKind<T> kind) where T : struct => probe.Has<T>();
    }

    private sealed class ClearEntity(World world, EntityId id) : IKindVisitor, IRelationKindVisitor
    {
        public void Visit<T>(PlainKind<T> kind) where T : struct
        {
            if (world.Has<T>(id))
                world.Remove<T>(id);
        }

        public void Visit<T>(RelationKind<T> kind) where T : struct, IRelation
        {
            foreach (Entity target in world.Targets<T>(id))
            {
                world.Unrelate<T>(id, target.Id);
            }

            foreach (Entity targeter in world.TargetedBy<T>(id))
            {
                world.Unrelate<T>(targeter.Id, id);
            }
        }
    }
}

public sealed record Dirty(
    IReadOnlyList<EntityId> Entities,
    IReadOnlyList<(EntityId Entity, int Kind)> Kinds,
    IReadOnlyList<EntityId> Spawns,
    IReadOnlyList<TerrainCarved> Carves,
    bool IsTerrainReset)
{
    public bool IsProjection { get; init; }

    public bool HasChanged<T>() where T : struct
    {
        int wanted = Registry.Of<T>().Id;
        foreach ((EntityId _, int kind) in Kinds)
        {
            if (kind == wanted)
                return true;
        }

        return false;
    }
}
