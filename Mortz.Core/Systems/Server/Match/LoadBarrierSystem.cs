using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Systems.Server.Presence;

namespace Mortz.Core.Systems.Server.Match;

[System(Stage.SESSION, typeof(DepartureSystem))]
internal sealed class LoadBarrierSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, { Kind: MatchPhaseKind.LOADING }))
            return;
        IReadOnlyList<(Entity Entity, PlayerName A)> players = stage.World.Query<PlayerName>();
        if (players.Count == 0)
        {
            match.Set(new Closing());
            return;
        }

        foreach ((Entity player, PlayerName _) in players)
        {
            if (player.Has<Loading>() && player.Body is not null)
                return;
        }

        match.Set(new MatchPhase(MatchPhaseKind.PLAYING));
        match.Set(new PlayStart(stage.Tick));
    }
}
