using System.Collections.Immutable;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Teams;
using Mortz.Core.Sim;
using Mortz.Core.Sim.Modifiers;
using Mortz.Core.Systems;
using Mortz.Core.Systems.Helpers;
using Mortz.Core.Systems.Movement;
using Mortz.Core.Systems.Server.Cleanup;
using Mortz.Core.Systems.Server.Combat;
using Mortz.Core.Systems.Server.Match;
using Mortz.Core.Terrain;
using Mortz.Runtime.Tests.Core;
using Mortz.Runtime.Tests.Server;
using Explosion = Mortz.Core.Components.Explosion;

namespace Mortz.Runtime.Tests.Ecs;

internal sealed class TestWorld : IDisposable
{
    public const string DEFAULT_MAP = "flat";

    private readonly Steps _steps = new();

    public World World { get; } = new();

    public FakeMapSource Maps { get; } = new();

    public MemoryScenarioStore Scenarios { get; } = new();

    public int Tick
    {
        get => World.Tick;
        set => World.Tick = value;
    }

    public TerrainMask Terrain => World.Terrain!;

    public Entity Match(MatchConfig config, TerrainMask terrain, IReadOnlyList<SpawnPoint>? spawnPoints = null,
        MapZones? zones = null, int victoryLapTicks = 0)
    {
        MatchConfig frozen = config.ToSnapshot().ToMutable();
        frozen.Clamp();
        MatchConfigSnapshot snapshot = frozen.ToSnapshot();
        World.LoadMap(new MapSnapshot
        {
            MapId = "test",
            DisplayName = "Test",
            Hash = "test-hash",
            Width = terrain.Width,
            Height = terrain.Height,
            SpawnPoints = [.. spawnPoints ?? []],
            Zones = zones ?? MapZones.None,
            InitialTerrain = terrain,
        });
        Entity match = World.Spawn();
        match.Set(new VictoryLapLength(victoryLapTicks));
        match.Set(new MatchPhase(MatchPhaseKind.PLAYING));
        match.Set(new PlayStart(Tick));
        if (snapshot.Rules.Teams)
        {
            foreach (Team side in Teams.All)
            {
                Side(side);
            }
        }

        match.Set(new ModeRulesSetting(snapshot.Rules));
        match.Set(new PhysicsSetting(snapshot.Physics));
        match.Set(new CombatSetting(snapshot.Combat));
        return match;
    }

    public Entity Session(MatchConfig? config = null, MapSnapshot? map = null, int victoryLapTicks = 0,
        bool joinInProgress = true)
    {
        MapSnapshot chosen = map ?? CreateMap(DEFAULT_MAP, "Flat");
        AddMap(chosen);
        MatchConfig rules = (config ?? new MatchConfig()).ToSnapshot().ToMutable();
        rules.Clamp();
        Entity session = World.Spawn();
        session.Set(new Session());
        WriteConfig(session, rules.ToSnapshot());
        session.Set(new MapChoice(chosen.MapId, chosen.DisplayName, chosen.Hash));
        session.Set(new VictoryLapLength(victoryLapTicks));
        if (joinInProgress)
            session.Set(new JoinInProgress());
        World.LoadMap(chosen);
        return session;
    }

    public void AddMap(MapSnapshot map)
    {
        Maps.Add(map);
        foreach ((Entity _, MapOption option) in World.Query<MapOption>())
        {
            if (option.Id == map.MapId)
                return;
        }

        Entity entry = World.Spawn();
        entry.Set(new MapOption(map.MapId, map.DisplayName));
    }

    public Entity AddMode(string id, string name, MatchConfig config)
    {
        MatchConfig clamped = config.ToSnapshot().ToMutable();
        clamped.Clamp();
        Entity mode = World.Spawn();
        mode.Set(new ModeOption(id, name));
        WriteConfig(mode, clamped.ToSnapshot());
        return mode;
    }

    public static MapSnapshot CreateMap(string id, string name, MapZones? zones = null) => new()
    {
        MapId = id,
        DisplayName = name,
        Hash = id + "-hash",
        Width = TestWorlds.WIDTH,
        Height = TestWorlds.HEIGHT,
        SpawnPoints = [],
        Zones = zones ?? MapZones.None,
        InitialTerrain = TestWorlds.Flat(),
    };

    public Entity Connect(string name)
    {
        Entity player = World.Spawn();
        player.Set(new PlayerName(name));
        player.Set(new Origin(name));
        player.Set(new Arriving());
        return player;
    }

    public void Disconnect(Entity player) => player.Set(new Leaving());

    public Entity Side(Team team)
    {
        foreach ((Entity existing, TeamSide side) in World.Query<TeamSide>())
        {
            if (side.Value == team)
                return existing;
        }

        Entity spawned = World.Spawn();
        spawned.Set(new TeamSide(team));
        return spawned;
    }

    public static MatchConfigSnapshot ReadConfig(Entity holder) => new(
        holder.Get<ModeRulesSetting>().Value,
        holder.Get<PhysicsSetting>().Value,
        holder.Get<CombatSetting>().Value);

    private static void WriteConfig(Entity holder, MatchConfigSnapshot config)
    {
        holder.Set(new ModeRulesSetting(config.Rules));
        holder.Set(new PhysicsSetting(config.Physics));
        holder.Set(new CombatSetting(config.Combat));
    }

    public Entity? FindMatch() => World.FindSingle<MatchPhase>()?.Entity;

    public string? Issue<TCommand>(Entity issuer, TCommand command) where TCommand : struct
    {
        return _steps.Issue(Context(), issuer, new ComponentValue<TCommand>(command), 0);
    }

    public void LoadAll()
    {
        Entity match = FindMatch() ?? throw new InvalidOperationException("No match is loading.");
        foreach ((Entity player, Loading _) in World.Query<Loading>())
        {
            Issue(player, new Loaded(match.Id));
        }
    }

    public Entity Player(Team? team = null)
    {
        Entity player = World.Spawn();
        player.Set(new PlayerName($"player {player.Id.Value}"));
        if (team is { } side)
            player.Relate<Squad>(Side(side));
        return player;
    }

    public Entity Body(Entity player)
    {
        Entity body = World.Spawn();
        body.Relate<Owner>(player);
        body.Set(new SpawnRequested());
        Run<StatsSystem>();
        Run<SpawnSystem>();
        return body;
    }

    public Entity Join(Team? team = null) => Body(Player(team));

    public void Input(Entity body, int seq, PlayerInput input)
    {
        if (!body.Exists)
            return;
        ImmutableArray<ConsumedInput> waiting = body.Find<InputInbox>()?.Inputs ?? [];
        body.Set(new InputInbox(waiting.Add(new ConsumedInput(seq, input))));
    }

    public void Teleport(Entity body, Vec2 position)
    {
        body.Set(new Position(position));
        body.Set(new Velocity(Vec2.Zero));
        body.Toggle<Grounded>(BodyShape.IsOnGround(Terrain, position));
        body.RemoveIfPresent<DashCooldown>();
        if (body.FindTargetedBy<Thrower>() is { } hook)
            hook.Despawn();
    }

    public void Kill(Entity body, Entity? killer = null, Entity? blast = null, bool isFall = false,
        bool isOwnGoal = false)
    {
        float belowThePit = Terrain.Height + SimConfig.DEATH_PIT_DEPTH + SimConfig.PLAYER_HALF_HEIGHT * 3;
        if (isFall)
            body.Set(new Position(new Vec2(0, belowThePit)));
        else
            Wound(body, killer, blast, isOwnGoal);
        Run<DeathSystem>();
    }

    public void Wound(Entity body, Entity? killer = null, Entity? blast = null, bool isOwnGoal = false)
    {
        Entity cause = World.Spawn();
        if (killer is { } credited)
            cause.Relate<Actor>(credited);
        if (blast is { } explosion)
            cause.Relate<Source>(explosion);
        if (isOwnGoal)
            cause.Set(new OwnGoal());
        body.Set(new Health(0));
        body.Relate<FatalHit>(cause);
    }

    public Entity Blast()
    {
        Entity explosion = World.Spawn();
        explosion.Set(new Transient());
        explosion.Set(new Explosion(0, -1));
        return explosion;
    }

    public void Judge()
    {
        StageContext stage = Context();
        foreach ((Stage when, ISystem system) in Pipelines.BuildStep())
        {
            if (when == Stage.RULES)
                system.Run(stage);
        }
    }

    public void NextFrame()
    {
        Tick++;
        Run<TransientSweepSystem>();
        Run<ExpirySystem>();
    }

    public Entity AddModifier(Entity body, StatsModifier modifier)
    {
        RemoveModifier(body, modifier.Id);
        Entity effect = World.Spawn();
        effect.Set(new ModifierEffect(modifier.Id, [.. modifier.Changes]));
        effect.Relate<Bearer>(body);
        Run<StatsSystem>();
        return effect;
    }

    public void RemoveModifier(Entity body, ModifierId id)
    {
        foreach (Entity modifier in body.TargetedBy<Bearer>())
        {
            if (modifier.Get<ModifierEffect>().Id == id)
                modifier.Despawn();
        }

        Run<StatsSystem>();
    }

    public void Run<TSystem>() where TSystem : ISystem, new()
    {
        new TSystem().Run(Context());
    }

    public void Predict<TSystem>(Entity body) where TSystem : ISystem, new()
    {
        new TSystem().Run(StageContext.ForPrediction(World, Tick, body));
    }

    public void Step()
    {
        Tick++;
        _steps.RunStep(Context());
    }

    public void Step(int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            Step();
        }
    }

    public IReadOnlyList<(Entity Entity, T Happening)> ListHappenings<T>() where T : struct
    {
        List<(Entity, T)> happenings = [];
        foreach ((Entity entity, T happening) in World.Query<T>())
        {
            if (entity.Has<Transient>())
                happenings.Add((entity, happening));
        }

        return happenings;
    }

    private StageContext Context() => StageContext.ForServer(World, Maps, Scenarios);

    public void Dispose() => World.Dispose();
}
