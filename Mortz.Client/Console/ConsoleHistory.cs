namespace Mortz.Client.Console;

public sealed class ConsoleHistory
{
    private const int MAX_ENTRIES = 500;

    private readonly List<string> _entries = [];
    private int? _browsing;
    private string _draft = "";

    public IReadOnlyList<string> Entries => _entries;

    public void Load(IEnumerable<string> lines)
    {
        _entries.Clear();
        foreach (string line in lines)
        {
            if (line != "" && !ConsoleLine.IsSecret(line))
                _entries.Add(line);
        }

        DropOldest();
        _browsing = null;
    }

    public void Append(string line)
    {
        _browsing = null;
        if (ConsoleLine.IsSecret(line))
            return;
        if (IsNewest(line))
            return;
        _entries.Add(line);
        DropOldest();
    }

    public string? Browse(string current, int step)
    {
        if (_browsing is not { } at)
        {
            if (step > 0)
                return null;
            return StartBrowsing(current);
        }

        int next = at + step;
        if (next < 0)
            return null;
        if (next >= _entries.Count)
        {
            _browsing = null;
            return _draft;
        }

        _browsing = next;
        return _entries[next];
    }

    private string? StartBrowsing(string current)
    {
        if (_entries.Count == 0)
            return null;
        _draft = current;
        _browsing = _entries.Count - 1;
        return _entries[^1];
    }

    private bool IsNewest(string line)
    {
        if (_entries.Count == 0)
            return false;
        return _entries[^1] == line;
    }

    private void DropOldest()
    {
        int excess = _entries.Count - MAX_ENTRIES;
        if (excess > 0)
            _entries.RemoveRange(0, excess);
    }
}
