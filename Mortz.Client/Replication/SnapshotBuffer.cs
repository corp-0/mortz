using Mortz.Core.Sim;
using Mortz.Protocol.Net;
using Mortz.Protocol.Replication;

namespace Mortz.Client.Replication;

/// <summary>
/// Client-side snapshot history + interpolation. The client renders the world
/// <see cref="NetConfig.INTERPOLATION_DELAY_TICKS"/> behind the newest snapshot,
/// lerping between the two snapshots that bracket the render tick. Out-of-order
/// arrivals (unreliable transport) are tolerated; stale ones are dropped.
/// </summary>
public sealed class SnapshotBuffer
{
    private readonly List<MatchSnapshot> _snapshots = [];
    private const int MAX_KEPT = 64;

    private int NewestRosterRevision => _snapshots.Count > 0 ? _snapshots[^1].RosterRevision : -1;

    public int NewestTick => _snapshots.Count > 0 ? _snapshots[^1].Tick : -1;

    public bool IsNewer(MatchSnapshot snapshot) => snapshot.Tick == NewestTick
        ? snapshot.RosterRevision > NewestRosterRevision
        : snapshot.Tick > NewestTick;

    public void Add(MatchSnapshot snapshot)
    {
        int i = _snapshots.FindLastIndex(s => s.Tick < snapshot.Tick);
        if (i == _snapshots.Count - 1) _snapshots.Add(snapshot);
        else if (_snapshots[i + 1].Tick == snapshot.Tick)
        {
            // A join can add its spawn at the bootstrap tick without advancing the world.
            if (snapshot.RosterRevision > _snapshots[i + 1].RosterRevision)
            {
                _snapshots[i + 1] = snapshot;
            }
            return;
        }
        else _snapshots.Insert(i + 1, snapshot);

        if (_snapshots.Count > MAX_KEPT)
            _snapshots.RemoveRange(0, _snapshots.Count - MAX_KEPT);
    }

    /// <summary>
    /// World state at fractional tick (newest - delay + subTickFraction),
    /// interpolated. A single snapshot is enough to produce a sample.
    /// </summary>
    public InterpolatedState? Sample(float renderTick)
    {
        if (_snapshots.Count == 0) return null;

        // Find the pair bracketing renderTick; clamp to the buffered range.
        MatchSnapshot older = _snapshots[0], newer = _snapshots[0];
        if (_snapshots.Count > 1)
        {
            if (renderTick < _snapshots[0].Tick)
            {
                newer = _snapshots[0];
            }
            else
            {
                newer = _snapshots[1];
                for (int i = _snapshots.Count - 1; i >= 1; i--)
                {
                    if (_snapshots[i - 1].Tick <= renderTick)
                    {
                        older = _snapshots[i - 1];
                        newer = _snapshots[i];
                        break;
                    }
                }
            }
        }

        float span = newer.Tick - older.Tick;
        float t = span > 0 ? Math.Clamp((renderTick - older.Tick) / span, 0f, 1f) : 1f;

        List<RenderPlayer> result = [];
        foreach (ReplicatedPlayer next in newer.Players)
        {
            PlayerState simulation = next.Simulation;
            foreach (ReplicatedPlayer previous in older.Players)
            {
                if (previous.Simulation.PeerId == simulation.PeerId)
                {
                    simulation.Position = Vec2.Lerp(previous.Simulation.Position, simulation.Position, t);
                    simulation.Aim = LerpAim(previous.Simulation.Aim, simulation.Aim, t);
                    break;
                }
            }
            // Rope comes from the newer snapshot as-is: the anchor is static
            // while attached, and the flying hook is too fast to bother lerping.
            // Ammo/reload/health too: they step at most once per snapshot anyway.
            result.Add(new RenderPlayer(simulation, next.Presentation));
        }

        return new InterpolatedState(result);
    }

    private static byte LerpAim(byte from, byte to, float t)
    {
        int shortestTurn = unchecked((sbyte)(byte)(to - from));
        return unchecked((byte)(from + (int)MathF.Round(shortestTurn * t)));
    }
}
