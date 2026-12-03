namespace Mortz.Core.Ecs;

[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
public sealed class VerbAttribute(string name) : Attribute
{
    public string Name { get; } = name;
    public string Description { get; init; } = "";
    public bool IsForEveryone { get; init; }
}

[AttributeUsage(AttributeTargets.Parameter, Inherited = false)]
public sealed class MayOmitAttribute : Attribute;
