using Mortz.Core.Sim;
using Mortz.Core.Sim.Modifiers;

namespace Mortz.Client.Players;

/// <summary>The latest replicated stats for one player in the current match.</summary>
public sealed class ClientMatchPlayer(PlayerStats baseStats)
{
    private StatsModifier[] _modifiers = [];

    public int ModifierRevision { get; private set; } = -1;
    public int ModifierEffectiveTick { get; private set; }

    public PlayerStats Stats { get; private set; } = baseStats;

    public IReadOnlyList<StatsModifier> Modifiers => _modifiers;

    public bool ApplyModifiers(PlayerStats stats, IReadOnlyList<StatsModifier> modifiers,
        int revision, int effectiveTick)
    {
        if (revision <= ModifierRevision)
            return false;
        ModifierRevision = revision;
        ModifierEffectiveTick = effectiveTick;
        Stats = stats;
        _modifiers = [.. modifiers];
        return true;
    }
}
