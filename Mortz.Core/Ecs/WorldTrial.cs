namespace Mortz.Core.Ecs;

internal sealed class WorldTrial : IDisposable
{
    private readonly World _world;
    private readonly int _depth;
    private bool _undone;

    internal WorldTrial(World world, int depth)
    {
        _world = world;
        _depth = depth;
    }

    public void Undo()
    {
        if (_undone)
            return;
        _undone = true;
        _world.UndoTrial(_depth);
    }

    public void Keep()
    {
        if (_undone)
            return;
        _undone = true;
        _world.KeepTrial(_depth);
    }

    public void Dispose() => Undo();
}
