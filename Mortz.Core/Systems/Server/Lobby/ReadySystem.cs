using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Lobby;

[System(Stage.COMMAND)]
internal sealed class ReadySystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity command, SetReady ready) in stage.World.Query<SetReady>())
        {
            Entity player = command.GetTarget<Issuer>();
            if (stage.World.FindSingle<MatchPhase>() is not null)
            {
                command.Set(new Refused("The lobby is closed while a match runs."));
                continue;
            }

            player.Toggle<Ready>(ready.IsReady);
        }
    }
}
