using System.Collections.Immutable;

namespace Mortz.Client.Console;

public enum DumpTone
{
    NUMBER,
    TEXT,
    FLAG,
    MISSING,
}

public abstract record DumpValue
{
    public abstract bool IsInline();
}

public sealed record DumpScalar(string Text, DumpTone Tone) : DumpValue
{
    public override bool IsInline() => true;
}

public sealed record DumpField(string Key, DumpValue Value);

public sealed record DumpTable(ImmutableArray<DumpField> Fields) : DumpValue
{
    private const int MOST_INLINE_FIELDS = 4;

    public override bool IsInline()
    {
        if (Fields.Length > MOST_INLINE_FIELDS)
            return false;
        foreach (DumpField field in Fields)
        {
            if (!field.Value.IsInline())
                return false;
        }

        return true;
    }
}

public sealed record DumpItem(DumpValue Value, int Repeats);

public sealed record DumpList(ImmutableArray<DumpItem> Items) : DumpValue
{
    private const int MOST_INLINE_ITEMS = 3;

    public override bool IsInline()
    {
        if (Items.Length > MOST_INLINE_ITEMS && !HasOnlyScalars())
            return false;
        foreach (DumpItem item in Items)
        {
            if (!item.Value.IsInline())
                return false;
        }

        return true;
    }

    private bool HasOnlyScalars()
    {
        foreach (DumpItem item in Items)
        {
            if (item.Value is not DumpScalar)
                return false;
        }

        return true;
    }
}

public sealed record DumpComponent(string Name, DumpTable Value);

public sealed record DumpRelation(string Name, ImmutableArray<string> Targets);
