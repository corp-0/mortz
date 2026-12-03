using System.Collections.Immutable;
using Mortz.Core.Ecs;
using Mortz.Core.Systems;

namespace Mortz.Runtime.Tests.Ecs;

internal sealed class MemoryScenarioStore : IScenarioStore
{
    private readonly Dictionary<string, ImmutableArray<EntityChange>> _saved = [];

    public void Save(string name, ImmutableArray<EntityChange> changes) => _saved[name] = changes;

    public ImmutableArray<EntityChange>? Load(string name) =>
        _saved.TryGetValue(name, out ImmutableArray<EntityChange> changes) ? changes : null;
}
