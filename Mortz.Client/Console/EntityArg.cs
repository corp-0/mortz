using System.Globalization;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Client.Console;

public sealed class EntityArg : ConsoleArg<EntityId>
{
    public const string ME = "me";
    public const string UNDER_CURSOR = ".";

    private const float PICK_RADIUS = 24;

    public override string WriteUsage(string name) => $"<{name}>";

    public override string? Read(string word, ArgScope scope, List<EntityId> values)
    {
        if (Resolve(word, scope) is not { } entity)
            return $"no such entity {word}";
        values.Add(entity);
        return null;
    }

    public override IEnumerable<ConsoleSuggestion> ListSuggestions(ArgScope scope, VerbArgument argument)
    {
        List<ConsoleSuggestion> suggestions = ListPlain([ME, UNDER_CURSOR]);
        foreach (Entity entity in scope.World.Entities())
        {
            if (entity.Id.Value < 0)
                continue;
            if (FindName(entity) is not { } name)
                continue;
            string number = entity.Id.Value.ToString(CultureInfo.InvariantCulture);
            suggestions.Add(new ConsoleSuggestion(number, $"{name}#{number}"));
        }

        return suggestions;
    }

    public static EntityId? Resolve(string word, ArgScope scope)
    {
        if (word == ME)
            return ResolveMe(scope);
        if (word == UNDER_CURSOR)
            return FindUnderCursor(scope);
        string digits = word.TrimStart('#');
        if (int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            return new EntityId(number);
        return null;
    }

    private static EntityId? ResolveMe(ArgScope scope)
    {
        if (scope.Player is not { } player)
            return null;
        if (player.Body is { } body)
            return body.Id;
        return player.Id;
    }

    private static EntityId? FindUnderCursor(ArgScope scope)
    {
        if (scope.Cursor is not { } cursor)
            return null;
        EntityId? nearest = null;
        float nearestDistance = PICK_RADIUS;
        foreach ((Entity entity, Position position) in scope.World.Query<Position>())
        {
            if (entity.Id.Value < 0)
                continue;
            float distance = (position.Value - cursor).Length();
            if (distance > nearestDistance)
                continue;
            nearest = entity.Id;
            nearestDistance = distance;
        }

        return nearest;
    }

    public static string? FindName(Entity entity)
    {
        if (entity.Find<PlayerName>() is { } name)
            return name.Value;
        if (entity.FindTarget<Owner>() is { } owner)
            return $"{owner.Find<PlayerName>()?.Value} body";
        if (entity.Has<ShellSeq>())
            return "shell";
        if (entity.FindTarget<Thrower>() is not null)
            return "hook";
        if (entity.Has<MatchPhase>())
            return "match";
        if (entity.Has<Core.Components.Session>())
            return "session";
        if (entity.Find<TeamSide>() is { } team)
            return $"team {team.Value}";
        return null;
    }
}
