namespace Mortz.Core.Chat;

/// <summary>The public dice roll: the server picks the value, clients only
/// display values inside the advertised range.</summary>
public static class DiceRoll
{
    public const int MIN = 1;
    public const int MAX = 100;

    public static bool TryParse(string? text, out int value) =>
        int.TryParse(text, out value) && value is >= MIN and <= MAX;

    public static (int Value, ulong Next) Roll(ulong state)
    {
        ulong next = state + 0x9E3779B97F4A7C15UL;
        ulong mixed = next;
        mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL;
        mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL;
        mixed ^= mixed >> 31;
        int value = MIN + (int)(mixed % (MAX - MIN + 1));
        return (value, next);
    }
}
