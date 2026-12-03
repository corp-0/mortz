namespace Mortz.Core.Ecs;

public interface IKindVisitor
{
    public void Visit<T>(PlainKind<T> kind) where T : struct;
}

public interface IRelationKindVisitor
{
    public void Visit<T>(RelationKind<T> kind) where T : struct, IRelation;
}

public abstract class ComponentKind(int id, string name, To to)
{
    public int Id { get; } = id;
    public string Name { get; } = name;
    public To To { get; } = to;

    public override string ToString() => Name;
}

public abstract class PlainKind(int id, string name, To to) : ComponentKind(id, name, to)
{
    public abstract Type ValueType { get; }
    public abstract ComponentValue? Read(Entity entity);
    public abstract bool IsOn(Entity entity);
    internal abstract void Remove(Entity entity);
    public abstract void Encode(BinaryWriter writer, ComponentValue value);
    public abstract ComponentValue Decode(BinaryReader reader);
    public abstract void Accept(IKindVisitor visitor);
}

public sealed class PlainKind<T>(
    int id,
    string name,
    To to,
    Action<BinaryWriter, T> write,
    Func<BinaryReader, T> read,
    Func<T, T, bool>? areEqual = null) : PlainKind(id, name, to) where T : struct
{
    public override Type ValueType => typeof(T);

    internal bool AreEqual(T before, T after)
    {
        if (areEqual is null)
            return EqualityComparer<T>.Default.Equals(before, after);
        return areEqual(before, after);
    }

    public override ComponentValue? Read(Entity entity)
    {
        if (!entity.TryGet(out T component))
            return null;
        return new ComponentValue<T>(component);
    }

    public override bool IsOn(Entity entity) => entity.Has<T>();

    internal override void Remove(Entity entity) => entity.RemoveIfPresent<T>();

    public override void Encode(BinaryWriter writer, ComponentValue value)
    {
        if (value is not ComponentValue<T> typed)
            throw new InvalidOperationException($"{value.Kind().Name} is not a {Name}.");
        write(writer, typed.Value);
    }

    public override ComponentValue Decode(BinaryReader reader) => new ComponentValue<T>(read(reader));

    public override void Accept(IKindVisitor visitor) => visitor.Visit(this);
}

public abstract class RelationKind(int id, string name, To to) : ComponentKind(id, name, to)
{
    public abstract IReadOnlyList<Entity> Targets(Entity entity);
    public abstract IReadOnlyList<Entity> TargetedBy(Entity entity);
    internal abstract void Replace(Entity entity, IReadOnlyList<EntityId> targets);
    public abstract void Accept(IRelationKindVisitor visitor);
}

public sealed class RelationKind<T>(int id, string name, To to) : RelationKind(id, name, to)
    where T : struct, IRelation
{
    public override IReadOnlyList<Entity> Targets(Entity entity) => entity.Targets<T>();

    public override IReadOnlyList<Entity> TargetedBy(Entity entity) => entity.TargetedBy<T>();

    internal override void Replace(Entity entity, IReadOnlyList<EntityId> targets)
    {
        foreach (Entity current in entity.Targets<T>())
        {
            if (!targets.Contains(current.Id))
                entity.Unrelate<T>(current);
        }

        foreach (EntityId target in targets)
        {
            entity.Relate<T>(entity.World[target]);
        }
    }

    public override void Accept(IRelationKindVisitor visitor) => visitor.Visit(this);
}

public abstract partial record ComponentValue
{
    public abstract ComponentKind Kind();
    internal abstract void WriteTo(Entity entity);
}

public sealed record ComponentValue<T>(T Value) : ComponentValue where T : struct
{
    public override ComponentKind Kind() => Registry.Of<T>();
    internal override void WriteTo(Entity entity) => entity.Set(Value);
}

public static class ComponentNames
{
    private static readonly Dictionary<string, ComponentKind> _byName = Index();

    public static ComponentKind Find(string name)
    {
        if (_byName.TryGetValue(name, out ComponentKind? kind))
            return kind;
        throw new KeyNotFoundException($"No component kind {name}.");
    }

    private static Dictionary<string, ComponentKind> Index()
    {
        Dictionary<string, ComponentKind> byName = new(StringComparer.Ordinal);
        foreach (ComponentKind kind in Registry.All)
        {
            byName[kind.Name] = kind;
        }

        return byName;
    }
}
