using System.Collections.Immutable;
using Godot;
using Mortz.Client.Presentation;
using Mortz.Core.Match.Objectives;
using Mortz.Core.Sim;

namespace Mortz.Client.Views;

public enum PresentedMortarSource
{
    AUTHORITATIVE,
    PREDICTED,
}

public readonly record struct PresentedMortarKey(PresentedMortarSource Source, long Id)
{
    public static PresentedMortarKey Of(int entityId) => new(
        entityId < 0 ? PresentedMortarSource.PREDICTED : PresentedMortarSource.AUTHORITATIVE, entityId);
}

public readonly record struct PresentedMortar(
    PresentedMortarKey Key,
    Vector2 Position,
    Vec2 Velocity);

public readonly record struct RopeSegment(Vector2 From, Vector2 To);

/// <summary>The immutable world sample consumed by both live and replay rendering.</summary>
public sealed record PresentedMatchFrame(
    float Tick,
    ImmutableArray<RenderBody> Players,
    ImmutableArray<PresentedMortar> Mortars,
    ImmutableArray<RopeSegment> Ropes)
{
    public ObjectiveState Objective { get; init; } = NoObjectiveState.Instance;
}
