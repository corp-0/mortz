using Godot;

namespace Mortz.Client.Console;

public partial class ConsoleView : Control
{
    [Signal]
    public delegate void SubmittedEventHandler(string line);

    [Signal]
    public delegate void EditedEventHandler(string line);

    [Signal]
    public delegate void CompletionRequestedEventHandler(string line);

    [Signal]
    public delegate void HistoryRequestedEventHandler(int step);

    private const string INDENT = "    ";

    private static readonly Rect2 _cellPadding = new(4, 1, 16, 1);

    [Export] private LineEdit _input = null!;
    [Export] private ItemList _suggestions = null!;
    [Export] private RichTextLabel _log = null!;
    [Export] private Color _typedColour = new(0.92f, 0.92f, 0.92f);
    [Export] private Color _infoColour = new(0.75f, 0.75f, 0.75f);
    [Export] private Color _acceptedColour = new(0.55f, 0.85f, 0.55f);
    [Export] private Color _refusedColour = new(1f, 0.4f, 0.4f);
    [Export] private Color _mutedColour = new(0.5f, 0.5f, 0.5f);
    [Export] private Color _idColour = new(1f, 0.78f, 0.4f);
    [Export] private Color _nameColour = new(1f, 1f, 1f);
    [Export] private Color _componentColour = new(0.55f, 0.75f, 1f);
    [Export] private Color _tagColour = new(0.78f, 0.62f, 0.95f);
    [Export] private Color _keyColour = new(0.62f, 0.62f, 0.62f);
    [Export] private Color _numberColour = new(0.55f, 0.9f, 0.85f);
    [Export] private Color _textColour = new(0.95f, 0.85f, 0.55f);
    [Export] private Color _flagColour = new(1f, 0.6f, 0.4f);
    [Export] private Color _rowColour = new(1f, 1f, 1f, 0.04f);

    private bool _isLogEmpty = true;
    private bool _isCellEmpty = true;

    public override void _Ready()
    {
        _log.Text = "";
        ShowSuggestions([]);
        _input.TextSubmitted += OnTextSubmitted;
        _input.TextChanged += OnTextChanged;
        _input.GuiInput += OnInputGuiInput;
    }

    public void FocusInput() => _input.GrabFocus();

    public void ReleaseInput() => _input.ReleaseFocus();

    public string GetLine() => _input.Text;

    public void SetLine(string line)
    {
        _input.Text = line;
        _input.CaretColumn = line.Length;
    }

    public void ShowSuggestions(IReadOnlyList<string> suggestions)
    {
        _suggestions.Clear();
        foreach (string suggestion in suggestions)
        {
            _suggestions.AddItem(suggestion);
        }

        _suggestions.Visible = suggestions.Count > 0;
    }

    public void SelectSuggestion(int index)
    {
        _suggestions.Select(index);
        _suggestions.EnsureCurrentIsVisible();
    }

    public void ClearLog()
    {
        _log.Clear();
        _isLogEmpty = true;
    }

    public void AppendTyped(string text)
    {
        if (!_isLogEmpty)
            _log.Newline();
        Write("> ", _mutedColour);
        Write(text, _typedColour);
        EndLine();
    }

    public void AppendInfo(string text)
    {
        Write(text, _infoColour);
        EndLine();
    }

    public void AppendAccepted(string text)
    {
        Write(text, _acceptedColour);
        EndLine();
    }

    public void AppendRefused(string text)
    {
        Write(text, _refusedColour);
        EndLine();
    }

    public void AppendUsage(string usage, string description)
    {
        _log.PushBold();
        Write(usage, _typedColour);
        _log.Pop();
        Write($"  {description}", _mutedColour);
        EndLine();
    }

    public void AppendDump(EntityDump dump)
    {
        _log.PushBold();
        Write(dump.Id, _idColour);
        Write(" ", _nameColour);
        Write(dump.Name, _nameColour);
        _log.Pop();
        EndLine();
        _log.PushTable(2);
        _log.SetTableColumnExpand(0, false);
        _log.SetTableColumnExpand(1, true);
        if (dump.Tags.Length > 0)
            AppendTagRow(dump.Tags);
        foreach (DumpComponent component in dump.Components)
        {
            AppendComponentRow(component);
        }

        foreach (DumpRelation relation in dump.Relations)
        {
            AppendRelationRow(relation);
        }

        _log.Pop();
        EndLine();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (!IsWheel(@event))
            return;
        AcceptEvent();
    }

    private void AppendTagRow(IReadOnlyList<string> tags)
    {
        OpenCell();
        Write("tags", _mutedColour);
        CloseCell();
        OpenCell();
        foreach (string tag in tags)
        {
            if (!_isCellEmpty)
                Write("  ", _mutedColour);
            Write(tag, _tagColour);
        }

        CloseCell();
    }

    private void AppendComponentRow(DumpComponent component)
    {
        OpenCell();
        Write(component.Name, _componentColour);
        CloseCell();
        OpenCell();
        WriteBlockTable(component.Value, 0);
        CloseCell();
    }

    private void AppendRelationRow(DumpRelation relation)
    {
        OpenCell();
        Write(relation.Name, _componentColour);
        Write(" ->", _mutedColour);
        CloseCell();
        OpenCell();
        foreach (string target in relation.Targets)
        {
            if (!_isCellEmpty)
                Write("  ", _mutedColour);
            Write(target, _idColour);
        }

        CloseCell();
    }

    private void OpenCell()
    {
        _log.PushCell();
        _log.SetCellPadding(_cellPadding);
        _log.SetCellRowBackgroundColor(_rowColour, Colors.Transparent);
        _isCellEmpty = true;
    }

    private void CloseCell() => _log.Pop();

    private void WriteBlockTable(DumpTable table, int depth)
    {
        bool isFirst = true;
        foreach (DumpField field in table.Fields)
        {
            if (!field.Value.IsInline())
                continue;
            if (!isFirst)
                Write("   ", _mutedColour);
            WriteInlineField(field);
            isFirst = false;
        }

        foreach (DumpField field in table.Fields)
        {
            if (field.Value.IsInline())
                continue;
            BreakCellLine(depth);
            Write(field.Key, _keyColour);
            WriteBlockValue(field.Value, depth + 1);
        }
    }

    private void WriteBlockValue(DumpValue value, int depth)
    {
        switch (value)
        {
            case DumpTable table:
                Write("  ", _mutedColour);
                WriteBlockTable(table, depth);
                break;
            case DumpList list:
                WriteBlockList(list, depth);
                break;
            default:
                Write(" ", _mutedColour);
                WriteInline(value);
                break;
        }
    }

    private void WriteBlockList(DumpList list, int depth)
    {
        foreach (DumpItem item in list.Items)
        {
            BreakCellLine(depth);
            Write("- ", _mutedColour);
            if (item.Value is DumpTable table && !table.IsInline())
                WriteBlockTable(table, depth + 1);
            else
                WriteInline(item.Value);
            WriteRepeats(item);
        }
    }

    private void BreakCellLine(int depth)
    {
        if (!_isCellEmpty)
            _log.AddText("\n");
        for (int level = 0; level < depth; level++)
        {
            _log.AddText(INDENT);
        }
    }

    private void WriteInlineField(DumpField field)
    {
        Write(field.Key, _keyColour);
        Write(" ", _keyColour);
        WriteInline(field.Value);
    }

    private void WriteInline(DumpValue value)
    {
        switch (value)
        {
            case DumpScalar scalar:
                Write(scalar.Text, GetToneColour(scalar.Tone));
                break;
            case DumpTable table:
                WriteInlineTable(table);
                break;
            case DumpList list:
                WriteInlineList(list);
                break;
        }
    }

    private void WriteInlineTable(DumpTable table)
    {
        Write("{", _mutedColour);
        bool isFirst = true;
        foreach (DumpField field in table.Fields)
        {
            if (!isFirst)
                Write("  ", _mutedColour);
            WriteInlineField(field);
            isFirst = false;
        }

        Write("}", _mutedColour);
    }

    private void WriteInlineList(DumpList list)
    {
        Write("[", _mutedColour);
        bool isFirst = true;
        foreach (DumpItem item in list.Items)
        {
            if (!isFirst)
                Write(", ", _mutedColour);
            WriteInline(item.Value);
            WriteRepeats(item);
            isFirst = false;
        }

        Write("]", _mutedColour);
    }

    private void WriteRepeats(DumpItem item)
    {
        if (item.Repeats <= 1)
            return;
        Write($" x{item.Repeats}", _mutedColour);
    }

    private Color GetToneColour(DumpTone tone) => tone switch
    {
        DumpTone.NUMBER => _numberColour,
        DumpTone.TEXT => _textColour,
        DumpTone.FLAG => _flagColour,
        _ => _mutedColour,
    };

    private void Write(string text, Color colour)
    {
        _log.PushColor(colour);
        _log.AddText(text);
        _log.Pop();
        _isCellEmpty = false;
        _isLogEmpty = false;
    }

    private void EndLine() => _log.Newline();

    private static bool IsWheel(InputEvent @event)
    {
        if (@event is not InputEventMouseButton button)
            return false;
        return button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft
            or MouseButton.WheelRight;
    }

    private void OnTextSubmitted(string line)
    {
        _input.Clear();
        ShowSuggestions([]);
        EmitSignal(SignalName.Submitted, line);
    }

    private void OnTextChanged(string line) => EmitSignal(SignalName.Edited, line);

    private void OnInputGuiInput(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_text_completion_replace", allowEcho: true))
        {
            _input.AcceptEvent();
            EmitSignal(SignalName.CompletionRequested, _input.Text);
            return;
        }

        if (GetHistoryStep(@event) is not { } step)
            return;
        _input.AcceptEvent();
        EmitSignal(SignalName.HistoryRequested, step);
    }

    private static int? GetHistoryStep(InputEvent @event)
    {
        if (@event.IsActionPressed("ui_up", allowEcho: true))
            return -1;
        if (@event.IsActionPressed("ui_down", allowEcho: true))
            return 1;
        return null;
    }
}
