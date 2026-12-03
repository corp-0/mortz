using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Chat;
using Mortz.Core.Sim;
using FileAccess = Godot.FileAccess;

namespace Mortz.Client.Console;

[Meta(typeof(IAutoNode))]
public partial class ConsolePresenter : Control
{
    private const string HISTORY_PATH = "user://console_history.txt";

    [Export] private ConsoleView _view = null!;

    [Dependency] private SessionConsole Console => this.DependOn<SessionConsole>();

    private readonly ConsoleHistory _history = new();
    private ConsoleCompletion _completion = null!;
    private CompletionCycle _cycle = null!;
    private bool _isOpen;

    public override void _Notification(int what) => this.Notify(what);

    public void OnReady() => Hide();

    public void OnResolved()
    {
        _completion = Console.CreateCompletion(FindCursor);
        _cycle = new CompletionCycle(_completion);
        _view.Submitted += OnSubmitted;
        _view.Edited += OnEdited;
        _view.CompletionRequested += OnCompletionRequested;
        _view.HistoryRequested += OnHistoryRequested;
        foreach (ConsoleEntry entry in Console.Entries)
        {
            ShowEntry(entry);
        }

        Console.EntryAdded += ShowEntry;
        LoadHistory();
    }

    public void OnExitTree()
    {
        Console.EntryAdded -= ShowEntry;
        ChatInputGuard.SetTyping(this, false);
    }

    public override void _Input(InputEvent @event)
    {
        if (!_isOpen)
            return;
        if (!@event.IsActionPressed("toggle_console") && !@event.IsActionPressed("ui_cancel"))
            return;
        Close();
        GetViewport().SetInputAsHandled();
    }

    public override void _ShortcutInput(InputEvent @event)
    {
        if (_isOpen)
            return;
        if (!@event.IsActionPressed("toggle_console"))
            return;
        Open();
        GetViewport().SetInputAsHandled();
    }

    private void Open()
    {
        _isOpen = true;
        Show();
        ChatInputGuard.SetTyping(this, true);
        _view.FocusInput();
        ShowSuggestionsFor(_view.GetLine());
    }

    private void Close()
    {
        _isOpen = false;
        _view.ReleaseInput();
        ChatInputGuard.SetTyping(this, false);
        Hide();
    }

    private Vec2? FindCursor()
    {
        Viewport viewport = GetViewport();
        Vector2 world = viewport.GetCanvasTransform().AffineInverse() * viewport.GetMousePosition();
        return new Vec2(world.X, world.Y);
    }

    private void OnSubmitted(string typed)
    {
        string line = typed.Trim();
        if (line == "")
            return;
        Console.Run(line, FindCursor());
        _history.Append(line);
        SaveHistory();
        _cycle.Forget();
        ShowSuggestionsFor("");
    }

    private void OnEdited(string line)
    {
        if (_cycle.IsProducedBy(line))
            return;
        _cycle.Forget();
        ShowSuggestionsFor(line);
    }

    private void OnCompletionRequested(string line)
    {
        if (_cycle.Complete(line) is not { } applied)
            return;
        _view.SetLine(applied);
        if (_cycle.Candidates.Length > 1)
        {
            _view.ShowSuggestions(ListLabels(_cycle.Candidates));
            _view.SelectSuggestion(_cycle.SelectedIndex);
            return;
        }

        ShowSuggestionsFor(applied);
    }

    private void OnHistoryRequested(int step)
    {
        if (_history.Browse(_view.GetLine(), step) is not { } recalled)
            return;
        _view.SetLine(recalled);
        _cycle.Forget();
        ShowSuggestionsFor(recalled);
    }

    private void LoadHistory()
    {
        if (!FileAccess.FileExists(HISTORY_PATH))
            return;
        using FileAccess? file = FileAccess.Open(HISTORY_PATH, FileAccess.ModeFlags.Read);
        if (file is null)
            return;
        List<string> entries = [];
        foreach (string line in file.GetAsText().Split('\n'))
        {
            entries.Add(line.Trim());
        }

        _history.Load(entries);
    }

    private void SaveHistory()
    {
        using FileAccess? file = FileAccess.Open(HISTORY_PATH, FileAccess.ModeFlags.Write);
        if (file is null)
            return;
        foreach (string entry in _history.Entries)
        {
            file.StoreLine(entry);
        }
    }

    private void ShowSuggestionsFor(string line) => _view.ShowSuggestions(ListLabels(_completion.ListSuggestions(line)));

    private static List<string> ListLabels(IEnumerable<ConsoleSuggestion> suggestions)
    {
        List<string> labels = [];
        foreach (ConsoleSuggestion suggestion in suggestions)
        {
            labels.Add(suggestion.Label);
        }

        return labels;
    }

    private void ShowEntry(ConsoleEntry entry)
    {
        switch (entry)
        {
            case ConsoleNote { Tone: ConsoleTone.TYPED } note:
                _view.AppendTyped(note.Text);
                break;
            case ConsoleNote { Tone: ConsoleTone.INFO } note:
                _view.AppendInfo(note.Text);
                break;
            case ConsoleNote { Tone: ConsoleTone.ACCEPTED } note:
                _view.AppendAccepted(note.Text);
                break;
            case ConsoleNote { Tone: ConsoleTone.REFUSED } note:
                _view.AppendRefused(note.Text);
                break;
            case ConsoleUsage usage:
                _view.AppendUsage(usage.Usage, usage.Description);
                break;
            case ConsoleDump dump:
                _view.AppendDump(dump.Dump);
                break;
            case ConsoleCleared:
                _view.ClearLog();
                break;
        }
    }
}
