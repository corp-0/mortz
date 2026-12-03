using System.Collections.Immutable;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Console;

[System(Stage.COMMAND, typeof(CheatGateSystem))]
internal sealed class SaveScenarioSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity command, SaveScenario save) in stage.World.QueryWithout<Refused, SaveScenario>())
        {
            if (stage.World.FindSingle<MatchPhase>() is null)
            {
                command.Set(new Refused("No match is running."));
                continue;
            }

            if (!IsValidName(save.Name.Name))
            {
                command.Set(new Refused("A scenario name is letters, digits, - and _."));
                continue;
            }

            stage.Scenarios.Save(save.Name.Name, Capture(stage.World));
        }
    }

    private static bool IsValidName(string name)
    {
        if (name.Length is 0 or > 64)
            return false;
        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_')
                return false;
        }

        return true;
    }

    private static ImmutableArray<EntityChange> Capture(World world)
    {
        ImmutableArray<EntityChange>.Builder changes = ImmutableArray.CreateBuilder<EntityChange>();
        foreach (Entity entity in world.Entities())
        {
            if (entity.Has<PlayerName>())
            {
                changes.Add(new Spawned(entity.Id));
                changes.Add(new ComponentSet(entity.Id, new ComponentValue<PlayerName>(entity.Get<PlayerName>())));
                continue;
            }

            if (!IsMatchEntity(entity))
                continue;
            changes.Add(new Spawned(entity.Id));
            foreach (PlainKind kind in Registry.Components)
            {
                if (kind.To == To.LOCAL)
                    continue;
                if (kind.Read(entity) is { } value)
                    changes.Add(new ComponentSet(entity.Id, ComponentJson.ShiftTicks(value, -world.Tick)));
            }

            foreach (RelationKind kind in Registry.Relations)
            {
                if (kind.To == To.LOCAL)
                    continue;
                IReadOnlyList<Entity> targets = kind.Targets(entity);
                if (targets.Count == 0)
                    continue;
                ImmutableArray<EntityId>.Builder ids = ImmutableArray.CreateBuilder<EntityId>(targets.Count);
                foreach (Entity target in targets)
                {
                    ids.Add(target.Id);
                }

                changes.Add(new RelationsSet(entity.Id, kind.Name, ids.MoveToImmutable()));
            }
        }

        changes.Add(world.CaptureTerrain());
        return changes.ToImmutable();
    }

    private static bool IsMatchEntity(Entity entity)
    {
        if (entity.Has<Session>() || entity.Has<ModeOption>() || entity.Has<MapOption>())
            return false;
        if (entity.Has<Transient>() || entity.Has<AdminAttempts>())
            return false;
        return entity.FindTarget<Issuer>() is null;
    }
}
