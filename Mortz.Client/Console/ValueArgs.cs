using System.Globalization;
using Mortz.Core.Commands;
using Mortz.Core.Systems.Server.Console;

namespace Mortz.Client.Console;

public sealed class TemplateNameArg : ConsoleArg<TemplateName>
{
    public override string WriteUsage(string name) => "<template>";

    public override string? Read(string word, ArgScope scope, List<TemplateName> values)
    {
        values.Add(new TemplateName(word.ToLowerInvariant()));
        return null;
    }

    public override IEnumerable<ConsoleSuggestion> ListSuggestions(ArgScope scope, VerbArgument argument) =>
        ListPlain([SpawnTemplateSystem.SHELL]);
}

public sealed class ScenarioNameArg : ConsoleArg<ScenarioName>
{
    public override string WriteUsage(string name) => "<name>";

    public override string? Read(string word, ArgScope scope, List<ScenarioName> values)
    {
        values.Add(new ScenarioName(word));
        return null;
    }
}

public sealed class FloatArg : ConsoleArg<float>
{
    private const string CURSOR_X = "X";
    private const string CURSOR_Y = "Y";

    public override string WriteUsage(string name) => $"<{name}>";

    public override string? Read(string word, ArgScope scope, List<float> values)
    {
        if (!float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
            return $"{word} is not a number";
        values.Add(value);
        return null;
    }

    public override IEnumerable<ConsoleSuggestion> ListSuggestions(ArgScope scope, VerbArgument argument)
    {
        if (scope.Cursor is not { } cursor)
            return [];
        if (argument.Name == CURSOR_X)
            return ListPlain([Write(cursor.X)]);
        if (argument.Name == CURSOR_Y)
            return ListPlain([Write(cursor.Y)]);
        return [];
    }

    private static string Write(float value) => MathF.Round(value).ToString(CultureInfo.InvariantCulture);
}

public readonly record struct Password(string Text);

public sealed class PasswordArg : ConsoleArg<Password>
{
    public override string WriteUsage(string name) => "<password>";

    public override string? Read(string word, ArgScope scope, List<Password> values)
    {
        values.Add(new Password(word));
        return null;
    }
}
