namespace Mortz.Client.Console;

public enum ConsoleTone
{
    TYPED,
    INFO,
    ACCEPTED,
    REFUSED,
}

public abstract record ConsoleEntry;

public sealed record ConsoleNote(string Text, ConsoleTone Tone) : ConsoleEntry;

public sealed record ConsoleUsage(string Usage, string Description) : ConsoleEntry;

public sealed record ConsoleDump(EntityDump Dump) : ConsoleEntry;

public sealed record ConsoleCleared : ConsoleEntry;
