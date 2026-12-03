using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Client.Console;

public sealed class ConsoleCompletion(World world, Func<Entity?> player, Func<Vec2?> cursor, Func<bool> mayCheat)
{
    public ImmutableArray<ConsoleSuggestion> ListSuggestions(string line)
    {
        string token = GetCurrentToken(line);
        ImmutableArray<ConsoleSuggestion>.Builder suggestions = ImmutableArray.CreateBuilder<ConsoleSuggestion>();
        foreach (ConsoleSuggestion candidate in ListCandidates(line, token))
        {
            if (candidate.IsMatchedBy(token))
                suggestions.Add(candidate);
        }

        return suggestions.ToImmutable();
    }

    public static string Apply(string line, ConsoleSuggestion chosen)
    {
        string suggestion = chosen.Insert;
        string token = GetCurrentToken(line);
        string applied = line[..^token.Length] + suggestion;
        if (line.Contains('{'))
            return applied;
        if (suggestion.StartsWith('{'))
            return applied;
        return applied + " ";
    }

    public static string WriteSkeleton(Type valueType)
    {
        if (BuildSkeleton(valueType) is not { } node)
            return "null";
        return node.ToJsonString(WorldDump.Options);
    }

    private static JsonNode? BuildSkeleton(Type type)
    {
        if (type.IsEnum)
            return JsonValue.Create(Enum.GetNames(type)[0]);
        if (type == typeof(string))
            return JsonValue.Create("");
        if (Nullable.GetUnderlyingType(type) is not null)
            return null;
        JsonTypeInfo info = WorldDump.Options.GetTypeInfo(type);
        if (info.Kind == JsonTypeInfoKind.Object)
            return BuildObjectSkeleton(info);
        if (info.Kind == JsonTypeInfoKind.Enumerable)
            return new JsonArray();
        if (info.Kind == JsonTypeInfoKind.Dictionary)
            return new JsonObject();
        return JsonSerializer.SerializeToNode(Activator.CreateInstance(type), type, WorldDump.Options);
    }

    private static JsonObject BuildObjectSkeleton(JsonTypeInfo info)
    {
        JsonObject skeleton = new();
        foreach (JsonPropertyInfo property in info.Properties)
        {
            skeleton[property.Name] = BuildSkeleton(property.PropertyType);
        }

        return skeleton;
    }

    private static string GetCurrentToken(string line)
    {
        bool hasJson = line.Contains('{');
        for (int i = line.Length - 1; i >= 0; i--)
        {
            char c = line[i];
            if (char.IsWhiteSpace(c))
                return line[(i + 1)..];
            if (!hasJson)
                continue;
            if (c is '{' or ',' or ':')
                return line[(i + 1)..];
        }

        return line;
    }

    private IEnumerable<ConsoleSuggestion> ListCandidates(string line, string token)
    {
        if (line.Contains('{'))
            return ListFieldCandidates(line, token);
        ImmutableArray<string> words = ConsoleTokens.Read(line[..^token.Length]).Words;
        if (words.Length == 0)
            return ListVerbNames();
        if (FindOfferedVerb(words[0]) is not { } verb)
            return [];
        int slot = words.Length - 1;
        if (slot >= verb.Arguments.Length)
            return [];
        VerbArgument argument = verb.Arguments[slot];
        return argument.Reader.ListSuggestions(ScopeFor(verb, words), argument);
    }

    private IEnumerable<ConsoleSuggestion> ListFieldCandidates(string line, string token)
    {
        ImmutableArray<string> words = ConsoleTokens.Read(line).Words;
        if (words.Length == 0)
            return [];
        if (FindOfferedVerb(words[0]) is not { } verb)
            return [];
        foreach (VerbArgument argument in verb.Arguments)
        {
            if (argument.Reader is ComponentFieldsArg fields)
                return fields.ListFieldSuggestions(line, token, ScopeFor(verb, words));
        }

        return [];
    }

    private List<ConsoleSuggestion> ListVerbNames()
    {
        List<ConsoleSuggestion> names = [];
        foreach (ConsoleVerb verb in ConsoleVerbs.List())
        {
            if (IsOffered(verb))
                names.Add(ConsoleSuggestion.Of(verb.Name));
        }

        return names;
    }

    private ConsoleVerb? FindOfferedVerb(string word)
    {
        if (ConsoleVerbs.Find(word.ToLowerInvariant()) is not { } verb)
            return null;
        if (!IsOffered(verb))
            return null;
        return verb;
    }

    private bool IsOffered(ConsoleVerb verb) => !verb.IsCheat() || mayCheat();

    private ArgScope ScopeFor(ConsoleVerb verb, ImmutableArray<string> words) =>
        new(world, player(), cursor(), verb, words[1..]);
}
