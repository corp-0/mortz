using Mortz.Core.Commands;
using Mortz.Core.Ecs;

namespace Mortz.Client.Console;

public sealed class HeldComponentArg : ConsoleArg<HeldComponent>
{
    public override string WriteUsage(string name) => "<Component>";

    public override string? Read(string word, ArgScope scope, List<HeldComponent> values)
    {
        values.Add(new HeldComponent(ComponentWords.Resolve(word)));
        return null;
    }

    public override IEnumerable<ConsoleSuggestion> ListSuggestions(ArgScope scope, VerbArgument argument) =>
        ListPlain(ComponentWords.List(scope, isHeld: true));
}

public sealed class NewComponentArg : ConsoleArg<NewComponent>
{
    public override string WriteUsage(string name) => "<Component>";

    public override string? Read(string word, ArgScope scope, List<NewComponent> values)
    {
        values.Add(new NewComponent(ComponentWords.Resolve(word)));
        return null;
    }

    public override IEnumerable<ConsoleSuggestion> ListSuggestions(ArgScope scope, VerbArgument argument) =>
        ListPlain(ComponentWords.List(scope, isHeld: false));
}

public sealed class RelationNameArg : ConsoleArg<RelationName>
{
    public override string WriteUsage(string name) => "<Relation>";

    public override string? Read(string word, ArgScope scope, List<RelationName> values)
    {
        values.Add(new RelationName(ComponentWords.Resolve(word)));
        return null;
    }

    public override IEnumerable<ConsoleSuggestion> ListSuggestions(ArgScope scope, VerbArgument argument)
    {
        SortedSet<string> names = new(StringComparer.Ordinal);
        foreach (RelationKind kind in Registry.Relations)
        {
            if (kind.To != To.LOCAL)
                names.Add(kind.Name);
        }

        return ListPlain(names);
    }
}

public static class ComponentWords
{
    public static string Resolve(string word)
    {
        foreach (ComponentKind kind in Registry.All)
        {
            if (string.Equals(kind.Name, word, StringComparison.OrdinalIgnoreCase))
                return kind.Name;
        }

        return word;
    }

    public static SortedSet<string> List(ArgScope scope, bool isHeld)
    {
        Entity? first = scope.FindFirstEntity();
        SortedSet<string> names = new(StringComparer.Ordinal);
        foreach (PlainKind kind in Registry.Components)
        {
            if (kind.To == To.LOCAL || Registry.Commands.Contains(kind))
                continue;
            if (first is { } entity && kind.IsOn(entity) != isHeld)
                continue;
            names.Add(kind.Name);
        }

        return names;
    }
}
