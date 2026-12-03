using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Explosion = Mortz.Core.Components.Explosion;

namespace Mortz.Client.Presentation;

public sealed record FinalKill(int Tick, EntityId Death, EntityId Victim, Vec2 DeathAt, EntityId? Explosion,
    Vec2? ImpactAt, int BlastRadius)
{
    public static FinalKill? Read(World world, int tick)
    {
        if (world.FindSingle<MatchPhase>() is not (Entity match, _))
            return null;
        if (match.FindTargetedBy<FinalBlow>() is not { } death || death.FindTarget<Victim>() is not { } victim)
            return null;
        Vec2 deathAt = death.Find<Position>()?.Value ?? Vec2.Zero;
        if (death.FindTarget<Source>() is not { } blast || !blast.TryGet(out Explosion explosion))
            return new FinalKill(tick, death.Id, victim.Id, deathAt, null, null, 0);
        Vec2 impactAt = blast.Find<Position>()?.Value ?? deathAt;
        return new FinalKill(tick, death.Id, victim.Id, deathAt, blast.Id, impactAt, explosion.Radius);
    }
}
