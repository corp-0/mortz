namespace Mortz.Client.Console;

public sealed class ArgWords(ArgScope scope)
{
    private int _next;

    public string? Read<T>(ConsoleArg<T> reader, string name, bool mayOmit, List<T> values)
    {
        if (_next < scope.Words.Length)
        {
            if (reader.Read(scope.Words[_next], scope, values) is { } error)
                return error;
            _next++;
            return null;
        }

        if (!mayOmit)
            return WriteUsageError();
        if (!reader.TryReadOmitted(scope, out T omitted))
            throw new InvalidOperationException($"{name} may be omitted but has no default.");
        values.Add(omitted);
        return null;
    }

    public string? FindLeftoverError()
    {
        if (_next < scope.Words.Length)
            return WriteUsageError();
        return null;
    }

    private string WriteUsageError() => $"usage: {scope.Verb.WriteUsage()}";
}
