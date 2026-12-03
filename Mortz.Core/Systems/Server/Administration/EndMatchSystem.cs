using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Administration;

[System(Stage.COMMAND, typeof(AdminGateSystem))]
internal sealed class EndMatchSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity command, EndMatch _) in stage.World.QueryWithout<Refused, EndMatch>())
        {
            if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _))
            {
                command.Set(new Refused("No match is running."));
                continue;
            }

            match.Set(new Closing());
            Entity stopped = stage.World.Spawn();
            stopped.Set(new Transient());
            stopped.Set(new MatchStopped());
            stopped.Relate<Actor>(command.GetTarget<Issuer>());
        }
    }
}
