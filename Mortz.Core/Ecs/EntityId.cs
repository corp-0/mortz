using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mortz.Core.Ecs;

[JsonConverter(typeof(EntityIdConverter))]
public readonly record struct EntityId(int Value) : IComparable<EntityId>
{
    public int CompareTo(EntityId other) => Value.CompareTo(other.Value);

    public override string ToString() => $"#{Value}";
}

internal sealed class EntityIdConverter : JsonConverter<EntityId>
{
    public override EntityId Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        new(reader.GetInt32());

    public override void Write(Utf8JsonWriter writer, EntityId value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value.Value);
}
