namespace Mortz.Client.Console;

public abstract class ConsoleArg
{
    public abstract string WriteUsage(string name);

    public virtual IEnumerable<ConsoleSuggestion> ListSuggestions(ArgScope scope, VerbArgument argument) => [];

    protected static List<ConsoleSuggestion> ListPlain(IEnumerable<string> texts)
    {
        List<ConsoleSuggestion> suggestions = [];
        foreach (string text in texts)
        {
            suggestions.Add(ConsoleSuggestion.Of(text));
        }

        return suggestions;
    }
}

public abstract class ConsoleArg<T> : ConsoleArg
{
    public abstract string? Read(string word, ArgScope scope, List<T> values);

    public virtual bool TryReadOmitted(ArgScope scope, out T value)
    {
        value = default!;
        return false;
    }
}
