using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mortz.Core.Ecs;

namespace Mortz.Client.Console;

public sealed record EntityDump(
    string Id,
    string Name,
    ImmutableArray<string> Tags,
    ImmutableArray<DumpComponent> Components,
    ImmutableArray<DumpRelation> Relations)
{
    public static EntityDump Of(Entity entity)
    {
        ImmutableArray<string>.Builder tags = ImmutableArray.CreateBuilder<string>();
        ImmutableArray<DumpComponent>.Builder components = ImmutableArray.CreateBuilder<DumpComponent>();
        foreach (PlainKind kind in Registry.Components)
        {
            if (kind.Read(entity) is not { } value)
                continue;
            JsonNode? node = JsonSerializer.SerializeToNode(value, WorldDump.Options)?["Value"];
            if (node is not JsonObject fields)
                continue;
            if (fields.Count == 0)
                tags.Add(kind.Name);
            else
                components.Add(new DumpComponent(kind.Name, ReadTable(fields)));
        }

        ImmutableArray<DumpRelation>.Builder relations = ImmutableArray.CreateBuilder<DumpRelation>();
        foreach (RelationKind kind in Registry.Relations)
        {
            IReadOnlyList<Entity> targets = kind.Targets(entity);
            if (targets.Count == 0)
                continue;
            List<string> ids = [];
            foreach (Entity target in targets)
            {
                ids.Add(target.Id.Value.ToString(CultureInfo.InvariantCulture));
            }

            relations.Add(new DumpRelation(kind.Name, [.. ids]));
        }

        string id = entity.Id.Value.ToString(CultureInfo.InvariantCulture);
        string name = EntityArg.FindName(entity) ?? "";
        return new EntityDump(id, name, tags.ToImmutable(), components.ToImmutable(), relations.ToImmutable());
    }

    private static DumpTable ReadTable(JsonObject table)
    {
        ImmutableArray<DumpField>.Builder fields = ImmutableArray.CreateBuilder<DumpField>();
        foreach ((string name, JsonNode? value) in table)
        {
            fields.Add(new DumpField(name, ReadValue(value)));
        }

        return new DumpTable(fields.ToImmutable());
    }

    private static DumpValue ReadValue(JsonNode? value)
    {
        switch (value)
        {
            case null:
                return new DumpScalar("none", DumpTone.MISSING);
            case JsonObject table:
                return ReadTable(table);
            case JsonArray array:
                return ReadList(array);
        }

        JsonElement element = value.GetValue<JsonElement>();
        return element.ValueKind switch
        {
            JsonValueKind.String => new DumpScalar(element.GetString() ?? "", DumpTone.TEXT),
            JsonValueKind.True => new DumpScalar("true", DumpTone.FLAG),
            JsonValueKind.False => new DumpScalar("false", DumpTone.FLAG),
            JsonValueKind.Number => new DumpScalar(WriteNumber(element.GetDouble()), DumpTone.NUMBER),
            _ => new DumpScalar("none", DumpTone.MISSING),
        };
    }

    private static string WriteNumber(double number) =>
        Math.Round(number, 3).ToString("0.###", CultureInfo.InvariantCulture);

    private static DumpList ReadList(JsonArray array)
    {
        ImmutableArray<DumpItem>.Builder items = ImmutableArray.CreateBuilder<DumpItem>();
        JsonNode? previous = null;
        int repeats = 0;
        foreach (JsonNode? item in array)
        {
            if (item is null)
                continue;
            if (previous is not null && JsonNode.DeepEquals(previous, item))
            {
                repeats++;
                continue;
            }

            if (previous is not null)
                items.Add(new DumpItem(ReadValue(previous), repeats));
            previous = item;
            repeats = 1;
        }

        if (previous is not null)
            items.Add(new DumpItem(ReadValue(previous), repeats));
        return new DumpList(items.ToImmutable());
    }
}
