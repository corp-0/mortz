using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Systems.Server.Match;

namespace Mortz.Core.Systems.Server.Presence;

[System(Stage.SESSION, typeof(ReturnToLobbySystem))]
internal sealed class ArrivalSystem : ISystem
{
    public void Run(StageContext stage)
    {
        bool isJoinable = stage.World.FindSingle<MatchPhase>() is (Entity _, MatchPhase { Kind: not MatchPhaseKind.VICTORY_LAP });
        foreach ((Entity player, Arriving _, PlayerName name) in stage.World.Query<Arriving, PlayerName>())
        {
            player.Remove<Arriving>();
            if (isJoinable)
                player.Set(new Loading());
            Entity line = stage.World.Spawn();
            line.Set(new Transient());
            line.Set(new Joined(name.Value));
        }
    }
}
