namespace Mortz.Core.Sim;

/// <summary>Selectable armor color names. Add color values here when the art is ready.</summary>
public enum ArmorColorState : byte
{
    Brass,
    Steel,
    Bronze,
    Tin,
    Chrome,
    Arsenic,
    Cobalt,
    Zirconium,
}

public static class ArmorColorStates
{
    private static readonly ArmorColorState[] _states = Enum.GetValues<ArmorColorState>();

    public static int Count => _states.Length;

    public static string Name(int index) =>
        index >= 0 && index < _states.Length ? _states[index].ToString() : nameof(ArmorColorState.Brass);
}
