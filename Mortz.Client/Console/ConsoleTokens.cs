using System.Collections.Immutable;

namespace Mortz.Client.Console;

public sealed record ConsoleTokens(ImmutableArray<string> Words)
{
    public static ConsoleTokens Read(string line)
    {
        string text = line.TrimStart();
        int verbEnd = FindVerbEnd(text);
        string verb = text[..verbEnd];
        if (ConsoleVerbs.Find(verb.ToLowerInvariant()) is { } found && found.IsSecret())
            return new ConsoleTokens(ReadVerbatim(verb, text[verbEnd..]));
        int braceAt = line.IndexOf('{');
        if (braceAt < 0)
            return new ConsoleTokens(SplitWords(line));
        return new ConsoleTokens(SplitWords(line[..braceAt]).Add(line[braceAt..].Trim()));
    }

    private static int FindVerbEnd(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsWhiteSpace(text[i]) || text[i] == '{')
                return i;
        }

        return text.Length;
    }

    private static ImmutableArray<string> ReadVerbatim(string verb, string rest)
    {
        string argument = rest.TrimStart();
        if (argument == "")
            return [verb];
        return [verb, argument];
    }

    private static ImmutableArray<string> SplitWords(string text) =>
        [.. text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)];
}
