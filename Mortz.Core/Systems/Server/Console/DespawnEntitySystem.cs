using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Console;

[System(Stage.COMMAND, typeof(CheatGateSystem))]
internal sealed class DespawnEntitySystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity command, DespawnEntity despawn) in stage.World.QueryWithout<Refused, DespawnEntity>())
        {
            if (TryDespawn(stage.World, despawn) is { } refusal)
                command.Set(new Refused(refusal));
        }
    }

    private static string? TryDespawn(World world, DespawnEntity despawn)
    {
        Entity entity = world[despawn.Entity];
        if (!entity.Exists)
            return $"There is no entity {despawn.Entity}.";
        if (entity.Has<Session>())
            return "The session stays.";
        if (entity.Has<PlayerName>())
            return "Players leave by disconnecting.";
        if (entity.Has<MatchPhase>())
            return "The match ends with endmatch.";
        if (entity.FindTarget<Issuer>() is not null)
            return "Commands despawn themselves.";
        foreach (Entity modifier in entity.TargetedBy<Bearer>())
        {
            modifier.Despawn();
        }

        entity.Despawn();
        return null;
    }
}
