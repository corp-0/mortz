using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Client.Console;

public static class ConsoleLine
{
    public static ParsedLine Parse(World world, Entity? player, Vec2? cursor, string line)
    {
        ConsoleTokens tokens = ConsoleTokens.Read(line);
        if (tokens.Words.Length == 0)
            return new LineError("empty line");
        if (ConsoleVerbs.Find(tokens.Words[0].ToLowerInvariant()) is not { } verb)
            return new LineError($"unknown verb {tokens.Words[0]}");
        ArgScope scope = new(world, player, cursor, verb, tokens.Words[1..]);
        return ConsoleVerbs.Parse(verb, scope);
    }

    public static bool IsSecret(string line)
    {
        ConsoleTokens tokens = ConsoleTokens.Read(line);
        if (tokens.Words.Length == 0)
            return false;
        if (ConsoleVerbs.Find(tokens.Words[0].ToLowerInvariant()) is not { } verb)
            return false;
        return verb.IsSecret();
    }

    public static string Redact(string line)
    {
        if (!IsSecret(line))
            return line;
        return ConsoleTokens.Read(line).Words[0];
    }
}
