using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Mortz.Core.Terrain;

namespace Mortz.Core.Ecs;

[JsonPolymorphic]
[JsonDerivedType(typeof(Spawned), "Spawned")]
[JsonDerivedType(typeof(Despawned), "Despawned")]
[JsonDerivedType(typeof(ComponentSet), "Set")]
[JsonDerivedType(typeof(ComponentRemoved), "Removed")]
[JsonDerivedType(typeof(RelationsSet), "Relations")]
[JsonDerivedType(typeof(TerrainCarved), "Carved")]
[JsonDerivedType(typeof(TerrainState), "Terrain")]
public abstract record EntityChange;

public sealed record Spawned(EntityId Entity) : EntityChange;

public sealed record Despawned(EntityId Entity) : EntityChange;

public sealed record ComponentSet(EntityId Entity, ComponentValue Value) : EntityChange;

public sealed record ComponentRemoved(EntityId Entity, string Kind) : EntityChange;

public sealed record RelationsSet(EntityId Entity, string Kind, ImmutableArray<EntityId> Targets) : EntityChange;

public sealed record TerrainCarved(int X, int Y, int Radius) : EntityChange;

public sealed record TerrainState(string MapId, string Hash, TerrainSyncEncoding Encoding, ImmutableArray<byte> Data)
    : EntityChange;

public sealed record WorldDelta(int Tick, ImmutableArray<EntityChange> Changes);

public sealed record StateFrame(int Tick, ImmutableArray<EntityChange> Entries);
