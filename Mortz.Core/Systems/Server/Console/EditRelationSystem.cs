using Mortz.Core.Commands;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Console;

[System(Stage.COMMAND, typeof(CheatGateSystem))]
internal sealed class EditRelationSystem : ISystem
{
    public void Run(StageContext stage)
    {
        World world = stage.World;
        foreach ((Entity command, RelateEntity relate) in world.QueryWithout<Refused, RelateEntity>())
        {
            if (TryRelate(world, relate) is { } refusal)
                command.Set(new Refused(refusal));
        }

        foreach ((Entity command, UnrelateEntity unrelate) in world.QueryWithout<Refused, UnrelateEntity>())
        {
            if (TryUnrelate(world, unrelate) is { } refusal)
                command.Set(new Refused(refusal));
        }
    }

    private static string? TryRelate(World world, RelateEntity relate)
    {
        if (RefuseSource(world, relate.Entity, relate.Kind.Name) is { } refusal)
            return refusal;
        if (!world[relate.Target].Exists)
            return $"There is no target {relate.Target}.";
        RelationKind kind = (RelationKind)ComponentNames.Find(relate.Kind.Name);
        List<EntityId> targets = ListTargets(kind, world[relate.Entity]);
        if (targets.Contains(relate.Target))
            return $"{relate.Entity} already has {kind.Name} to {relate.Target}.";
        targets.Add(relate.Target);
        kind.Replace(world[relate.Entity], targets);
        return null;
    }

    private static string? TryUnrelate(World world, UnrelateEntity unrelate)
    {
        if (RefuseSource(world, unrelate.Entity, unrelate.Kind.Name) is { } refusal)
            return refusal;
        RelationKind kind = (RelationKind)ComponentNames.Find(unrelate.Kind.Name);
        List<EntityId> targets = ListTargets(kind, world[unrelate.Entity]);
        if (!targets.Remove(unrelate.Target))
            return $"{unrelate.Entity} has no {kind.Name} to {unrelate.Target}.";
        kind.Replace(world[unrelate.Entity], targets);
        return null;
    }

    private static string? RefuseSource(World world, EntityId id, string kindName)
    {
        if (!world[id].Exists)
            return $"There is no entity {id}.";
        if (ComponentNames.Find(kindName) is not RelationKind kind)
            return $"{kindName} is not a relation.";
        if (kind.To == To.LOCAL || Registry.Of<Issuer>() == kind)
            return $"{kind.Name} is not world state.";
        return null;
    }

    private static List<EntityId> ListTargets(RelationKind kind, Entity entity)
    {
        List<EntityId> targets = [];
        foreach (Entity target in kind.Targets(entity))
        {
            targets.Add(target.Id);
        }

        return targets;
    }
}
