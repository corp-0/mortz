using System.Collections.Immutable;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems;

public interface IScenarioStore
{
    public void Save(string name, ImmutableArray<EntityChange> changes);

    public ImmutableArray<EntityChange>? Load(string name);
}
