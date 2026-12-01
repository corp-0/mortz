using System.Collections.Immutable;
using Mortz.Client.Replication;
using Mortz.Core.Sim;
using Mortz.Extensions;
using Mortz.Protocol.Replication;

namespace Mortz.Client.Views;

/// <summary>Samples live interpolation and prediction without touching scene nodes.</summary>
public sealed class LiveMatchFrameBuilder
{
    public PresentedMatchFrame Build(
        float tick,
        InterpolatedState remoteState,
        int localId,
        PlayerState? localState,
        Vec2 localCorrection,
        byte localAim,
        IReadOnlyList<RenderMortar> authoritativeMortars,
        IReadOnlyList<(int SpawnSeq, MortarState Shell)> predictedMortars,
        IReadOnlySet<int> completedPredictedMortars)
    {
        ImmutableArray<RenderPlayer>.Builder players = ImmutableArray.CreateBuilder<RenderPlayer>();
        ImmutableArray<RopeSegment>.Builder ropes = ImmutableArray.CreateBuilder<RopeSegment>();
        PlayerPresentationState localPresentation = default;

        foreach (RenderPlayer player in remoteState.Players)
        {
            if (player.PeerId == localId)
            {
                localPresentation = player.Presentation;
                continue;
            }

            AddPlayer(player, players, ropes);
        }

        if (localState is PlayerState local)
        {
            PlayerState corrected = local with
            {
                Position = local.Position + localCorrection,
                Aim = localAim,
            };
            AddPlayer(new RenderPlayer(corrected, localPresentation), players, ropes);
        }

        ImmutableArray<PresentedMortar>.Builder mortars =
            ImmutableArray.CreateBuilder<PresentedMortar>();
        HashSet<int> predictedSeqs = predictedMortars
            .Select(entry => entry.SpawnSeq)
            .ToHashSet();
        foreach (RenderMortar mortar in authoritativeMortars)
        {
            if (!ShouldRenderAuthoritative(
                    mortar, localId, predictedSeqs, completedPredictedMortars))
                continue;
            mortars.Add(new PresentedMortar(
                PresentedMortarKey.Authoritative(mortar.Id),
                mortar.Position.ToVector2(),
                mortar.Velocity));
        }

        foreach ((int spawnSeq, MortarState shell) in predictedMortars)
        {
            mortars.Add(new PresentedMortar(
                PresentedMortarKey.Predicted(spawnSeq),
                shell.Position.ToVector2(),
                shell.Velocity));
        }

        return new PresentedMatchFrame(
            tick,
            players.ToImmutable(),
            mortars.ToImmutable(),
            ropes.ToImmutable());
    }

    public static bool ShouldRenderAuthoritative(
        in RenderMortar mortar,
        int localId,
        IReadOnlySet<int> predictedSeqs,
        IReadOnlySet<int> completedSeqs) =>
        mortar.OwnerId != localId || mortar.Deflected ||
        (!predictedSeqs.Contains(mortar.SpawnSeq) &&
         !completedSeqs.Contains(mortar.SpawnSeq));

    private static void AddPlayer(
        RenderPlayer player,
        ImmutableArray<RenderPlayer>.Builder players,
        ImmutableArray<RopeSegment>.Builder ropes)
    {
        players.Add(player);
        PlayerState simulation = player.Simulation;
        if (simulation.Rope == RopeMode.NONE)
            return;
        ropes.Add(new RopeSegment(simulation.BodyCenter.ToVector2(), simulation.RopePoint.ToVector2()));
    }
}
