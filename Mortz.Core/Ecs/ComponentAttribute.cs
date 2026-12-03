namespace Mortz.Core.Ecs;

public enum To
{
    BOTH,
    ONLY_SERVER,
    LOCAL,
}

[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
public sealed class ComponentAttribute(To to = To.BOTH) : Attribute
{
    public To To { get; } = to;
}

public interface IRelation;

[AttributeUsage(AttributeTargets.Property)]
public sealed class WorldTickAttribute : Attribute;
