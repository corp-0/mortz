using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Mortz.Core.Ecs;

public static class WorldDump
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        Converters = { new JsonStringEnumConverter() },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    public static string Of(World world)
    {
        StringBuilder dump = new();
        foreach (Entity entity in world.Entities())
        {
            dump.Append(Of(entity));
        }

        return dump.ToString();
    }

    public static string Of(Entity entity)
    {
        StringBuilder dump = new();
        dump.AppendLine(entity.ToString());
        foreach (PlainKind kind in Registry.Components)
        {
            if (kind.Read(entity) is not { } value)
                continue;
            dump.AppendLine($"  {JsonSerializer.Serialize(value, Options)}");
        }

        foreach (RelationKind kind in Registry.Relations)
        {
            IReadOnlyList<Entity> targets = kind.Targets(entity);
            if (targets.Count == 0)
                continue;
            dump.AppendLine($"  {kind.Name} -> {string.Join(" ", targets)}");
        }

        return dump.ToString();
    }
}
