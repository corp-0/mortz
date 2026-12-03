using System.Collections.Immutable;
using Mortz.Client.Presentation;
using Mortz.Client.Session;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Extensions;

namespace Mortz.Client.Views;

public static class LiveMatchFrameBuilder
{
    public static PresentedMatchFrame Build(ClientSession session, float renderTick, Vec2 localCorrection,
        byte localAim)
    {
        World world = session.World;
        Entity? localPlayer = session.Player;
        int remoteTick = (int)renderTick;
        ImmutableArray<RenderBody>.Builder bodies = ImmutableArray.CreateBuilder<RenderBody>();
        ImmutableArray<RopeSegment>.Builder ropes = ImmutableArray.CreateBuilder<RopeSegment>();
        foreach ((Entity body, Position position) in world.Query<Position>())
        {
            if (body.FindTarget<Owner>() is not { } player)
                continue;
            bool isLocal = player == localPlayer;
            Vec2 at = isLocal ? position.Value + localCorrection : Sample(session, body, renderTick);
            Vec2? hook = FindHook(session, body, renderTick, isLocal);
            int tick = isLocal ? session.PredictedTick : remoteTick;
            if (RenderBody.Read(body, tick, at, hook) is not { } read)
                continue;
            if (isLocal)
                read = read with { Aim = localAim };
            else
                read = read with { Aim = SampleAim(session, body, renderTick) };
            bodies.Add(read);
            if (hook is { } point && read.IsAlive)
                ropes.Add(new RopeSegment(read.BodyCenter.ToVector2(), point.ToVector2()));
        }

        ImmutableArray<PresentedMortar>.Builder shells = ImmutableArray.CreateBuilder<PresentedMortar>();
        foreach ((Entity shell, ShellSeq _, Position position, Velocity velocity) in
                 world.Query<ShellSeq, Position, Velocity>())
        {
            if (!IsOwnShell(shell, localPlayer))
                continue;
            shells.Add(new PresentedMortar(PresentedMortarKey.Of(shell.Id.Value), position.Value.ToVector2(),
                velocity.Value));
        }

        foreach (SampledShell shell in session.History.SampleShells(renderTick))
        {
            if (localPlayer is { } local && shell.Firer == local.Id)
                continue;
            shells.Add(new PresentedMortar(PresentedMortarKey.Of(shell.Id.Value), shell.At.ToVector2(),
                shell.Heading));
        }

        return new PresentedMatchFrame(renderTick, bodies.ToImmutable(), shells.ToImmutable(), ropes.ToImmutable());
    }

    private static bool IsOwnShell(Entity shell, Entity? localPlayer)
    {
        if (shell.Id.Value < 0)
            return true;
        return localPlayer is { } local && shell.FindTarget<Shooter>() == local;
    }

    private static Vec2 Sample(ClientSession session, Entity entity, float renderTick) =>
        session.History.Sample(entity.Id, renderTick) ?? entity.Get<Position>().Value;

    private static byte SampleAim(ClientSession session, Entity body, float renderTick) =>
        session.History.SampleAim(body.Id, renderTick) ?? body.Find<Aim>()?.Value ?? 0;

    private static Vec2? FindHook(ClientSession session, Entity body, float renderTick, bool isLocal)
    {
        if (body.FindTargetedBy<Thrower>() is not { } hook)
            return null;
        if (!hook.TryGet(out Position position))
            return null;
        return isLocal ? position.Value : Sample(session, hook, renderTick);
    }
}
