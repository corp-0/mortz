using Mortz.Core.Ecs;

namespace Mortz.Core.Commands;

public interface ICheat : IAdminOnly;

public readonly record struct HeldComponent(string Name)
{
    public override string ToString() => Name;
}

public readonly record struct NewComponent(string Name)
{
    public override string ToString() => Name;
}

public readonly record struct ComponentFields(string Json)
{
    public override string ToString() => Json;
}

public readonly record struct RelationName(string Name)
{
    public override string ToString() => Name;
}

public readonly record struct TemplateName(string Name)
{
    public override string ToString() => Name;
}

public readonly record struct ScenarioName(string Name)
{
    public override string ToString() => Name;
}

[Command]
[Verb("set", Description = "Merge JSON fields into a component the entity has.")]
public readonly record struct SetComponent(EntityId Entity, HeldComponent Kind, ComponentFields Fields) : ICheat;

[Command]
[Verb("add", Description = "Give the entity a component it lacks.")]
public readonly record struct AddComponent(EntityId Entity, NewComponent Kind, [MayOmit] ComponentFields Fields)
    : ICheat;

[Command]
[Verb("remove", Description = "Take a component off the entity.")]
public readonly record struct RemoveComponent(EntityId Entity, HeldComponent Kind) : ICheat;

[Command]
[Verb("despawn", Description = "Remove the entity and what hangs off it.")]
public readonly record struct DespawnEntity(EntityId Entity) : ICheat;

[Command]
[Verb("relate", Description = "Link the entity to a target.")]
public readonly record struct RelateEntity(EntityId Entity, RelationName Kind, EntityId Target) : ICheat;

[Command]
[Verb("unrelate", Description = "Unlink the entity from a target.")]
public readonly record struct UnrelateEntity(EntityId Entity, RelationName Kind, EntityId Target) : ICheat;

[Command]
[Verb("spawn", Description = "Spawn a template at a spot with a velocity.")]
public readonly record struct SpawnTemplate(TemplateName Template, float X, float Y, float VelocityX, float VelocityY)
    : ICheat;

[Command]
[Verb("save", Description = "Save the running match as a scenario.")]
public readonly record struct SaveScenario(ScenarioName Name) : ICheat;

[Command]
[Verb("load", Description = "Load a scenario into the running match.")]
public readonly record struct LoadScenario(ScenarioName Name) : ICheat;
