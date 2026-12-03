using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Match;

[System(Stage.SESSION)]
internal sealed class VictoryLapSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, { Kind: MatchPhaseKind.VICTORY_LAP }))
            return;
        foreach ((Entity player, Loading _) in stage.World.Query<Loading>())
        {
            if (player.Body is null)
                player.Remove<Loading>();
        }

        if (match.TryGet(out LobbyTimer lap) && lap.Until > stage.Tick)
            return;
        match.Set(new Closing());
    }
}
