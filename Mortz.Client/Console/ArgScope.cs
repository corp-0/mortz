using System.Collections.Immutable;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Client.Console;

public sealed record ArgScope(World World, Entity? Player, Vec2? Cursor, ConsoleVerb Verb, ImmutableArray<string> Words)
{
    public string? FindWord(Type argumentType)
    {
        for (int i = 0; i < Verb.Arguments.Length && i < Words.Length; i++)
        {
            if (Verb.Arguments[i].Type == argumentType)
                return Words[i];
        }

        return null;
    }

    public Entity? FindFirstEntity()
    {
        if (FindWord(typeof(EntityId)) is not { } word)
            return null;
        if (EntityArg.Resolve(word, this) is not { } id)
            return null;
        Entity entity = World[id];
        if (!entity.Exists)
            return null;
        return entity;
    }

    public bool HasArgument(Type argumentType)
    {
        foreach (VerbArgument argument in Verb.Arguments)
        {
            if (argument.Type == argumentType)
                return true;
        }

        return false;
    }
}
