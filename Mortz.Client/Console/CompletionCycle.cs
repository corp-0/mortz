using System.Collections.Immutable;

namespace Mortz.Client.Console;

public sealed class CompletionCycle(ConsoleCompletion completion)
{
    private string _base = "";
    private string? _applied;
    private ImmutableArray<ConsoleSuggestion> _candidates = [];
    private int _index = -1;

    public ImmutableArray<ConsoleSuggestion> Candidates => _candidates;

    public int SelectedIndex => _index;

    public bool IsProducedBy(string line) => line == _applied;

    public string? Complete(string line)
    {
        if (IsProducedBy(line))
            return Advance();
        return Start(line);
    }

    public void Forget()
    {
        _base = "";
        _applied = null;
        _candidates = [];
        _index = -1;
    }

    private string? Start(string line)
    {
        Forget();
        ImmutableArray<ConsoleSuggestion> suggestions = completion.ListSuggestions(line);
        if (suggestions.Length == 0)
            return null;
        if (suggestions.Length == 1)
            return ConsoleCompletion.Apply(line, suggestions[0]);
        _base = line;
        _candidates = suggestions;
        _index = 0;
        return Remember(ConsoleCompletion.Apply(_base, _candidates[_index]));
    }

    private string Advance()
    {
        _index = (_index + 1) % _candidates.Length;
        return Remember(ConsoleCompletion.Apply(_base, _candidates[_index]));
    }

    private string Remember(string applied)
    {
        _applied = applied;
        return applied;
    }
}
