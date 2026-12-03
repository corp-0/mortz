using System.Collections.Immutable;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Terrain;

namespace Mortz.Core.Systems;

internal sealed class StageContext
{
    private readonly Entity? _predictedBody;

    private StageContext(World world, int tick, IMapSource maps, IScenarioStore scenarios, Entity? predictedBody,
        bool isPrediction)
    {
        World = world;
        Tick = tick;
        Maps = maps;
        Scenarios = scenarios;
        _predictedBody = predictedBody;
        IsPrediction = isPrediction;
    }

    public World World { get; }
    public int Tick { get; }
    public IMapSource Maps { get; }
    public IScenarioStore Scenarios { get; }
    public bool IsPrediction { get; }

    public static StageContext ForServer(World world, IMapSource maps, IScenarioStore scenarios) =>
        new(world, world.Tick, maps, scenarios, null, false);

    public static StageContext ForPrediction(World world, int tick, Entity body) =>
        new(world, tick, NoMaps.Instance, NoScenarios.Instance, body, true);

    public static StageContext ForLocal(World world, int tick) =>
        new(world, tick, NoMaps.Instance, NoScenarios.Instance, null, true);

    public bool IsSubject(Entity entity)
    {
        if (!IsPrediction)
            return true;
        if (entity.Id.Value < 0)
            return true;
        if (_predictedBody is not { } body)
            return false;
        if (entity == body)
            return true;
        if (entity.FindTarget<Thrower>() == body)
            return true;
        if (!entity.Has<ShellSeq>())
            return false;
        return entity.FindTarget<Shooter>() == body.FindTarget<Owner>();
    }

    private sealed class NoMaps : IMapSource
    {
        public static NoMaps Instance { get; } = new();

        public MapSnapshot? Load(string mapId) => null;
    }

    private sealed class NoScenarios : IScenarioStore
    {
        public static NoScenarios Instance { get; } = new();

        public void Save(string name, ImmutableArray<EntityChange> changes) =>
            throw new InvalidOperationException("Prediction never saves scenarios.");

        public ImmutableArray<EntityChange>? Load(string name) => null;
    }
}
