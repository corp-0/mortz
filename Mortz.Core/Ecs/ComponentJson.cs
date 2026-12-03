using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Mortz.Core.Ecs;

internal static class ComponentJson
{
    public static bool IsObject<T>() where T : struct =>
        WorldDump.Options.GetTypeInfo(typeof(T)).Kind == JsonTypeInfoKind.Object;

    public static T Merge<T>(T current, JsonNode patch) where T : struct
    {
        if (!IsObject<T>())
            return Deserialize<T>(patch);
        if (patch is not JsonObject fields)
            throw new JsonException($"{typeof(T).Name} takes a JSON object.");
        JsonObject value = Serialize(current);
        Overlay(value, fields);
        return Deserialize<T>(value);
    }

    public static T Create<T>(JsonNode? given) where T : struct
    {
        if (!IsObject<T>())
            return Deserialize<T>(given ?? throw new JsonException($"{typeof(T).Name} needs a value."));
        JsonObject fields = given as JsonObject ?? new JsonObject();
        if (given is not null and not JsonObject)
            throw new JsonException($"{typeof(T).Name} takes a JSON object.");
        if (FindMissingField<T>(fields) is { } missing)
            throw new JsonException($"{typeof(T).Name} needs {missing}.");
        return Deserialize<T>(fields);
    }

    public static ComponentValue ShiftTicks(ComponentValue value, int ticks)
    {
        ShiftVisitor shift = new(value, ticks);
        if (value.Kind() is PlainKind kind)
            kind.Accept(shift);
        return shift.Shifted;
    }

    private static T ShiftTicks<T>(T value, int ticks) where T : struct
    {
        List<string> tickFields = ListTickFields<T>();
        if (tickFields.Count == 0)
            return value;
        JsonObject fields = Serialize(value);
        foreach (string name in tickFields)
        {
            int at = fields[name]!.GetValue<int>();
            fields[name] = at + ticks;
        }

        return Deserialize<T>(fields);
    }

    private static List<string> ListTickFields<T>() where T : struct
    {
        List<string> names = [];
        if (!IsObject<T>())
            return names;
        JsonTypeInfo info = WorldDump.Options.GetTypeInfo(typeof(T));
        foreach (JsonPropertyInfo property in info.Properties)
        {
            if (property.AttributeProvider?.IsDefined(typeof(WorldTickAttribute), false) == true)
                names.Add(property.Name);
        }

        return names;
    }

    private static void Overlay(JsonObject value, JsonObject patch)
    {
        foreach ((string name, JsonNode? field) in patch)
        {
            if (value[name] is JsonObject current && field is JsonObject nested)
            {
                Overlay(current, nested);
                continue;
            }

            value[name] = field?.DeepClone();
        }
    }

    private static JsonObject Serialize<T>(T value) where T : struct =>
        JsonSerializer.SerializeToNode(value, WorldDump.Options) as JsonObject ??
        throw new JsonException($"{typeof(T).Name} is not a JSON object.");

    private static T Deserialize<T>(JsonNode value) where T : struct => value.Deserialize<T>(WorldDump.Options);

    private static string? FindMissingField<T>(JsonObject fields) where T : struct
    {
        JsonTypeInfo info = WorldDump.Options.GetTypeInfo(typeof(T));
        foreach (JsonPropertyInfo property in info.Properties)
        {
            if (property.Set is null && property.AssociatedParameter is null)
                continue;
            if (!fields.ContainsKey(property.Name))
                return property.Name;
        }

        return null;
    }

    private sealed class ShiftVisitor(ComponentValue original, int ticks) : IKindVisitor
    {
        public ComponentValue Shifted { get; private set; } = original;

        public void Visit<T>(PlainKind<T> kind) where T : struct
        {
            T typed = ((ComponentValue<T>)Shifted).Value;
            Shifted = new ComponentValue<T>(ShiftTicks(typed, ticks));
        }
    }
}
