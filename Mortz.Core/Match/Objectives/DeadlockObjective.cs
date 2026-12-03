using Mortz.Core.Match.Teams;
using Mortz.Core.Sim;

namespace Mortz.Core.Match.Objectives;

public static class DeadlockObjective
{
    public const int CAPACITY = 100 * SimConfig.TICK_RATE;
}

/// <summary>Progress is measured against Capacity. grace is ticks until decay if the team stays absent.</summary>
public record DeadlockObjectiveState(int Capacity, decimal BlueProgress, decimal RedProgress,
    bool BlueOccupied, bool RedOccupied, int BlueGraceTicks, int RedGraceTicks,
    bool BlueDecaying, bool RedDecaying, Team? Capture) : ObjectiveState
{
    public decimal NeutralProgress => Capacity - BlueProgress - RedProgress;
    public bool IsDeadlocked => BlueOccupied && RedOccupied && NeutralProgress == 0 && Capture == null;
}
