using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Client.Session;

public readonly record struct SampledShell(EntityId Id, EntityId? Firer, Vec2 At, Vec2 Heading);

public sealed class PositionHistory
{
    public const int CAPACITY = 64;

    private readonly List<(int Tick, Dictionary<EntityId, Vec2> Positions, Dictionary<EntityId, byte> Aims)> _ticks =
        [];
    private readonly Dictionary<EntityId, ShellSpan> _shells = [];

    public int NewestTick => _ticks.Count == 0 ? 0 : _ticks[^1].Tick;

    public void Record(World world)
    {
        if (_ticks.Count > 0 && _ticks[^1].Tick >= world.Tick)
        {
            Fill(_ticks[^1].Positions, _ticks[^1].Aims, world);
            RecordShells(world, _ticks[^1].Tick);
            return;
        }

        (Dictionary<EntityId, Vec2> positions, Dictionary<EntityId, byte> aims) = RecycleOldest();
        positions.Clear();
        aims.Clear();
        Fill(positions, aims, world);
        _ticks.Add((world.Tick, positions, aims));
        RecordShells(world, world.Tick);
        ForgetOldShells();
    }

    public IReadOnlyList<SampledShell> SampleShells(float tick)
    {
        List<SampledShell> sampled = [];
        foreach ((EntityId id, ShellSpan span) in _shells)
        {
            if (tick < span.First || tick > span.Last)
                continue;
            if (Sample(id, tick) is not { } at)
                continue;
            Vec2 from = Sample(id, MathF.Max(tick - 1, span.First)) ?? at;
            Vec2 to = Sample(id, MathF.Min(tick + 1, span.Last)) ?? at;
            sampled.Add(new SampledShell(id, span.Firer, at, to - from));
        }

        return sampled;
    }

    public Vec2? Sample(EntityId entity, float tick)
    {
        (int Tick, Vec2 Position)? before = null;
        foreach ((int at, Dictionary<EntityId, Vec2> positions, _) in _ticks)
        {
            if (!positions.TryGetValue(entity, out Vec2 position))
                continue;
            if (at <= tick)
            {
                before = (at, position);
                continue;
            }

            if (before is not { } from)
                return position;
            float t = (tick - from.Tick) / (at - from.Tick);
            return from.Position + (position - from.Position) * t;
        }

        return before?.Position;
    }

    public byte? SampleAim(EntityId entity, float tick)
    {
        (int Tick, byte Aim)? before = null;
        foreach ((int at, _, Dictionary<EntityId, byte> aims) in _ticks)
        {
            if (!aims.TryGetValue(entity, out byte aim))
                continue;
            if (at <= tick)
            {
                before = (at, aim);
                continue;
            }

            if (before is not { } from)
                return aim;
            float t = (tick - from.Tick) / (at - from.Tick);
            return LerpAim(from.Aim, aim, t);
        }

        return before?.Aim;
    }

    public void Clear()
    {
        _ticks.Clear();
        _shells.Clear();
    }

    private static byte LerpAim(byte from, byte to, float t)
    {
        int shortestTurn = unchecked((sbyte)(byte)(to - from));
        return unchecked((byte)(from + (int)MathF.Round(shortestTurn * t)));
    }

    private static void Fill(Dictionary<EntityId, Vec2> positions, Dictionary<EntityId, byte> aims, World world)
    {
        foreach ((Entity entity, Position position) in world.Query<Position>())
        {
            if (entity.Id.Value > 0)
                positions[entity.Id] = position.Value;
        }

        foreach ((Entity entity, Aim aim) in world.Query<Aim>())
        {
            if (entity.Id.Value > 0)
                aims[entity.Id] = aim.Value;
        }
    }

    private void RecordShells(World world, int tick)
    {
        foreach ((Entity shell, ShellSeq _, Position _) in world.Query<ShellSeq, Position>())
        {
            if (shell.Id.Value < 0)
                continue;
            int first = _shells.TryGetValue(shell.Id, out ShellSpan known) ? known.First : tick;
            _shells[shell.Id] = new ShellSpan(first, tick, shell.FindTarget<Shooter>()?.Id);
        }
    }

    private void ForgetOldShells()
    {
        int oldest = _ticks[0].Tick;
        List<EntityId> gone = [];
        foreach ((EntityId id, ShellSpan span) in _shells)
        {
            if (span.Last < oldest)
                gone.Add(id);
        }

        foreach (EntityId id in gone)
        {
            _shells.Remove(id);
        }
    }

    private (Dictionary<EntityId, Vec2> Positions, Dictionary<EntityId, byte> Aims) RecycleOldest()
    {
        if (_ticks.Count < CAPACITY)
            return ([], []);
        (int _, Dictionary<EntityId, Vec2> positions, Dictionary<EntityId, byte> aims) = _ticks[0];
        _ticks.RemoveAt(0);
        return (positions, aims);
    }

    private readonly record struct ShellSpan(int First, int Last, EntityId? Firer);
}
