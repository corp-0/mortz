using System.Collections.Immutable;
using Mortz.Core.Commands;

namespace Mortz.Client.Console;

public sealed record ConsoleVerb(string Name, string Description, Type ResultType, ImmutableArray<VerbArgument> Arguments)
{
    public bool IsCheat() => typeof(ICheat).IsAssignableFrom(ResultType);

    public bool IsSecret() => ResultType == typeof(AdminLine);

    public string WriteUsage()
    {
        List<string> words = [Name];
        foreach (VerbArgument argument in Arguments)
        {
            words.Add(argument.WriteUsage());
        }

        return string.Join(' ', words);
    }
}

public sealed record VerbArgument(string Name, Type Type, ConsoleArg Reader, bool MayOmit)
{
    public string WriteUsage()
    {
        string usage = Reader.WriteUsage(Name.ToLowerInvariant());
        if (MayOmit)
            return $"[{usage}]";
        return usage;
    }
}
