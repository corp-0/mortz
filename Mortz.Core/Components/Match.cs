using Mortz.Core.Ecs;

namespace Mortz.Core.Components;

public enum MatchPhaseKind : byte
{
    LOADING,
    PLAYING,
    VICTORY_LAP,
}

[Component]
public readonly record struct MatchPhase(MatchPhaseKind Kind);

[Component]
public readonly record struct LobbyTimer(int Until);

[Component]
public readonly record struct EmptyTimer(int Until);

[Component(To.ONLY_SERVER)]
public readonly record struct Closing;
