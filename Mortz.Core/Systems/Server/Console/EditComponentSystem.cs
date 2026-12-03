using System.Text.Json;
using System.Text.Json.Nodes;
using Mortz.Core.Commands;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Console;

[System(Stage.COMMAND, typeof(CheatGateSystem))]
internal sealed class EditComponentSystem : ISystem
{
    public void Run(StageContext stage)
    {
        World world = stage.World;
        foreach ((Entity command, SetComponent set) in world.QueryWithout<Refused, SetComponent>())
        {
            if (TrySet(world, set) is { } refusal)
                command.Set(new Refused(refusal));
        }

        foreach ((Entity command, AddComponent add) in world.QueryWithout<Refused, AddComponent>())
        {
            if (TryAdd(world, add) is { } refusal)
                command.Set(new Refused(refusal));
        }

        foreach ((Entity command, RemoveComponent remove) in world.QueryWithout<Refused, RemoveComponent>())
        {
            if (TryRemove(world, remove) is { } refusal)
                command.Set(new Refused(refusal));
        }
    }

    private static string? TrySet(World world, SetComponent set)
    {
        if (RefuseTarget(world, set.Entity, set.Kind.Name) is { } refusal)
            return refusal;
        Entity entity = world[set.Entity];
        PlainKind kind = (PlainKind)ComponentNames.Find(set.Kind.Name);
        if (!kind.IsOn(entity))
            return $"{set.Entity} has no {kind.Name}.";
        try
        {
            JsonNode patch = JsonNode.Parse(set.Fields.Json) ?? throw new JsonException("The fields are empty.");
            kind.Accept(new SetMerged(entity, patch));
            return null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException
                                              or NotSupportedException)
        {
            return exception.Message;
        }
    }

    private static string? TryAdd(World world, AddComponent add)
    {
        if (RefuseTarget(world, add.Entity, add.Kind.Name) is { } refusal)
            return refusal;
        Entity entity = world[add.Entity];
        PlainKind kind = (PlainKind)ComponentNames.Find(add.Kind.Name);
        if (kind.IsOn(entity))
            return $"{add.Entity} already has {kind.Name}.";
        try
        {
            JsonNode? given = add.Fields.Json.Length == 0 ? null : JsonNode.Parse(add.Fields.Json);
            kind.Accept(new AddCreated(entity, given));
            return null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException
                                              or NotSupportedException)
        {
            return exception.Message;
        }
    }

    private static string? TryRemove(World world, RemoveComponent remove)
    {
        if (RefuseTarget(world, remove.Entity, remove.Kind.Name) is { } refusal)
            return refusal;
        Entity entity = world[remove.Entity];
        PlainKind kind = (PlainKind)ComponentNames.Find(remove.Kind.Name);
        if (!kind.IsOn(entity))
            return $"{remove.Entity} has no {kind.Name}.";
        kind.Remove(entity);
        return null;
    }

    private static string? RefuseTarget(World world, EntityId id, string kindName)
    {
        if (!world[id].Exists)
            return $"There is no entity {id}.";
        if (ComponentNames.Find(kindName) is not PlainKind kind)
            return $"{kindName} is a relation.";
        if (kind.To == To.LOCAL || Registry.Commands.Contains(kind))
            return $"{kind.Name} is not world state.";
        return null;
    }

    private sealed class SetMerged(Entity entity, JsonNode patch) : IKindVisitor
    {
        public void Visit<T>(PlainKind<T> kind) where T : struct =>
            entity.Set(ComponentJson.Merge(entity.Get<T>(), patch));
    }

    private sealed class AddCreated(Entity entity, JsonNode? given) : IKindVisitor
    {
        public void Visit<T>(PlainKind<T> kind) where T : struct => entity.Set(ComponentJson.Create<T>(given));
    }
}
