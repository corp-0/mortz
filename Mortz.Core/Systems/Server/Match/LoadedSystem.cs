using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Match;

[System(Stage.COMMAND)]
internal sealed class LoadedSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity command, Loaded loaded) in stage.World.Query<Loaded>())
        {
            Entity player = command.GetTarget<Issuer>();
            if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _) || match.Id != loaded.Match ||
                !player.Has<Loading>())
            {
                command.Set(new Refused("That match is not loading for you."));
                continue;
            }

            player.Remove<Loading>();
            if (player.Body is not null)
                continue;
            if (stage.World.GetSingle<Session>().Entity.Has<JoinInProgress>())
                player.Set(new SeatRequested());
            else
                player.Set(new Spectator());
        }
    }
}
