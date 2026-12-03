using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Mortz.Core.Commands;
using Mortz.Core.Ecs;

namespace Mortz.Client.Console;

public sealed class ComponentFieldsArg : ConsoleArg<ComponentFields>
{
    public override string WriteUsage(string name) => "<json>";

    public override string? Read(string word, ArgScope scope, List<ComponentFields> values)
    {
        values.Add(new ComponentFields(word));
        return null;
    }

    public override bool TryReadOmitted(ArgScope scope, out ComponentFields value)
    {
        value = new ComponentFields("");
        return true;
    }

    public override IEnumerable<ConsoleSuggestion> ListSuggestions(ArgScope scope, VerbArgument argument)
    {
        if (FindKind(scope) is not { } kind)
            return [];
        if (!scope.HasArgument(typeof(NewComponent)) && scope.FindFirstEntity() is { } entity)
        {
            CurrentJson current = new(entity);
            kind.Accept(current);
            if (current.Json is { } json)
                return ListPlain([json]);
        }

        return ListPlain([ConsoleCompletion.WriteSkeleton(kind.ValueType)]);
    }

    public IEnumerable<ConsoleSuggestion> ListFieldSuggestions(string line, string token, ArgScope scope)
    {
        if (FindKind(scope) is not { } kind)
            return [];
        JsonTypeInfo info = WorldDump.Options.GetTypeInfo(kind.ValueType);
        if (info.Kind != JsonTypeInfoKind.Object)
            return [];
        int previousAt = FindPreviousSignificant(line, line.Length - token.Length - 1);
        if (previousAt < 0)
            return [];
        if (line[previousAt] == ':')
            return ListPlain(ListEnumNames(line, previousAt, info));
        if (line[previousAt] is '{' or ',')
            return ListPlain(ListMissingFieldNames(line[line.IndexOf('{')..], info));
        return [];
    }

    private static PlainKind? FindKind(ArgScope scope)
    {
        string word = scope.FindWord(typeof(HeldComponent)) ?? scope.FindWord(typeof(NewComponent)) ?? "";
        foreach (PlainKind kind in Registry.Components)
        {
            if (string.Equals(kind.Name, word, StringComparison.OrdinalIgnoreCase))
                return kind;
        }

        return null;
    }

    private static List<string> ListEnumNames(string line, int colonAt, JsonTypeInfo info)
    {
        int closeAt = FindPreviousSignificant(line, colonAt - 1);
        if (closeAt < 1)
            return [];
        if (line[closeAt] != '"')
            return [];
        int openAt = line.LastIndexOf('"', closeAt - 1);
        if (openAt < 0)
            return [];
        string name = line[(openAt + 1)..closeAt];
        List<string> names = [];
        foreach (JsonPropertyInfo property in info.Properties)
        {
            if (property.Name != name)
                continue;
            if (!property.PropertyType.IsEnum)
                continue;
            foreach (string enumName in Enum.GetNames(property.PropertyType))
            {
                names.Add($"\"{enumName}\"");
            }
        }

        return names;
    }

    private static List<string> ListMissingFieldNames(string json, JsonTypeInfo info)
    {
        List<string> names = [];
        foreach (JsonPropertyInfo property in info.Properties)
        {
            if (!json.Contains($"\"{property.Name}\""))
                names.Add($"\"{property.Name}\": ");
        }

        return names;
    }

    private static int FindPreviousSignificant(string line, int from)
    {
        for (int i = from; i >= 0; i--)
        {
            if (!char.IsWhiteSpace(line[i]))
                return i;
        }

        return -1;
    }

    private sealed class CurrentJson(Entity entity) : IKindVisitor
    {
        public string? Json { get; private set; }

        public void Visit<T>(PlainKind<T> kind) where T : struct
        {
            if (!entity.TryGet(out T value))
                return;
            Json = JsonSerializer.Serialize(value, WorldDump.Options);
        }
    }
}
