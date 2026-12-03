using System.Collections.Immutable;
using Mortz.Core.Ecs;

namespace Mortz.Client.Console;

public static class ConsoleVerbs
{
    private static readonly EntityArg _entityReader = new();
    private static readonly PasswordArg _passwordReader = new();
    private static readonly ImmutableArray<ConsoleVerb> _all = ListVerbs();

    public static ImmutableArray<ConsoleVerb> List() => _all;

    public static ConsoleVerb? Find(string name)
    {
        foreach (ConsoleVerb verb in _all)
        {
            if (verb.Name == name)
                return verb;
        }

        return null;
    }

    public static ParsedLine Parse(ConsoleVerb verb, ArgScope scope)
    {
        ArgWords words = new(scope);
        if (verb.ResultType == typeof(InspectLine))
        {
            List<EntityId> entities = [];
            if (words.Read(_entityReader, "Entity", false, entities) is { } error)
                return new LineError(error);
            if (words.FindLeftoverError() is { } leftover)
                return new LineError(leftover);
            return new InspectLine(entities[0]);
        }

        if (verb.ResultType == typeof(AdminLine))
        {
            List<Password> passwords = [];
            if (words.Read(_passwordReader, "Password", false, passwords) is { } error)
                return new LineError(error);
            if (words.FindLeftoverError() is { } leftover)
                return new LineError(leftover);
            return new AdminLine(passwords[0].Text);
        }

        if (FindBareLine(verb) is not { } bare)
            return CommandVerbs.Parse(verb, scope);
        if (words.FindLeftoverError() is { } extra)
            return new LineError(extra);
        return bare;
    }

    private static ParsedLine? FindBareLine(ConsoleVerb verb)
    {
        if (verb.ResultType == typeof(HelpLine))
            return new HelpLine();
        if (verb.ResultType == typeof(ClearLine))
            return new ClearLine();
        if (verb.ResultType == typeof(QuitLine))
            return new QuitLine();
        return null;
    }

    private static ImmutableArray<ConsoleVerb> ListVerbs()
    {
        ImmutableArray<ConsoleVerb>.Builder verbs = ImmutableArray.CreateBuilder<ConsoleVerb>();
        verbs.Add(new ConsoleVerb("get", "Show every component and relation of an entity.", typeof(InspectLine),
            [new VerbArgument("Entity", typeof(EntityId), _entityReader, false)]));
        verbs.Add(new ConsoleVerb("admin", "Authenticate as the server admin.", typeof(AdminLine),
            [new VerbArgument("Password", typeof(Password), _passwordReader, false)]));
        verbs.Add(new ConsoleVerb("help", "List the console verbs.", typeof(HelpLine), []));
        verbs.Add(new ConsoleVerb("clear", "Clear the console log.", typeof(ClearLine), []));
        verbs.Add(new ConsoleVerb("quit", "Disconnect from the server.", typeof(QuitLine), []));
        verbs.AddRange(CommandVerbs.List());
        verbs.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return verbs.ToImmutable();
    }
}
