namespace Mortz.Client.Console;

public readonly record struct ConsoleSuggestion(string Insert, string Label)
{
    public static ConsoleSuggestion Of(string text) => new(text, text);

    public bool IsMatchedBy(string token)
    {
        if (Insert.StartsWith(token, StringComparison.OrdinalIgnoreCase))
            return true;
        foreach (string word in Label.Split([' ', '#'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.StartsWith(token, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
