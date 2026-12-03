using Mortz.Core.Components;

namespace Mortz.Core.Ecs;

public readonly record struct Entity : IComparable<Entity>
{
    private readonly World _world;

    internal Entity(World world, EntityId id)
    {
        _world = world;
        Id = id;
    }

    public EntityId Id { get; }

    internal World World => _world;

    public bool Exists => _world.Exists(Id);
    public Entity? Body => FindTargetedBy<Owner>();

    public bool Has<T>() where T : struct => _world.Has<T>(Id);

    public T Get<T>() where T : struct => _world.Get<T>(Id);

    public bool TryGet<T>(out T component) where T : struct => _world.TryGet(Id, out component);

    public T? Find<T>() where T : struct
    {
        if (!_world.TryGet(Id, out T component))
            return null;
        return component;
    }

    public bool Relates<TRelation>(Entity target) where TRelation : struct, IRelation =>
        _world.Relates<TRelation>(Id, target.Id);

    public IReadOnlyList<Entity> Targets<TRelation>() where TRelation : struct, IRelation =>
        _world.Targets<TRelation>(Id);

    public Entity? FindTarget<TRelation>() where TRelation : struct, IRelation => _world.FindTarget<TRelation>(Id);

    public Entity GetTarget<TRelation>() where TRelation : struct, IRelation =>
        _world.FindTarget<TRelation>(Id) ??
        throw new InvalidOperationException($"Entity {Id} has no {typeof(TRelation).Name} target.");

    public IReadOnlyList<Entity> TargetedBy<TRelation>() where TRelation : struct, IRelation =>
        _world.TargetedBy<TRelation>(Id);

    public Entity? FindTargetedBy<TRelation>() where TRelation : struct, IRelation =>
        _world.FindTargetedBy<TRelation>(Id);

    public Entity GetTargetedBy<TRelation>() where TRelation : struct, IRelation =>
        _world.FindTargetedBy<TRelation>(Id) ??
        throw new InvalidOperationException($"Entity {Id} is not targeted by any {typeof(TRelation).Name}.");

    internal void Set<T>(T component) where T : struct => _world.Set(Id, component);

    internal void Remove<T>() where T : struct => _world.Remove<T>(Id);

    internal void RemoveIfPresent<T>() where T : struct
    {
        if (_world.Has<T>(Id))
            _world.Remove<T>(Id);
    }

    internal void Toggle<T>(bool isOn) where T : struct
    {
        if (isOn)
            _world.Set(Id, new T());
        else
            RemoveIfPresent<T>();
    }

    internal void Relate<TRelation>(Entity target) where TRelation : struct, IRelation =>
        _world.Relate<TRelation>(Id, target.Id);

    internal void Unrelate<TRelation>(Entity target) where TRelation : struct, IRelation =>
        _world.Unrelate<TRelation>(Id, target.Id);

    internal void Despawn() => _world.Despawn(Id);

    public int CompareTo(Entity other) => Id.CompareTo(other.Id);

    public override string ToString() => Id.ToString();
}
