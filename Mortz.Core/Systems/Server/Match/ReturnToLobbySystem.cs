using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Terrain;

namespace Mortz.Core.Systems.Server.Match;

[System(Stage.SESSION, typeof(LoadBarrierSystem), typeof(VictoryLapSystem), typeof(EmptyMatchSystem))]
internal sealed class ReturnToLobbySystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _) || !match.Has<Closing>())
            return;
        foreach (Entity entity in stage.World.Entities())
        {
            if (!IsKept(entity))
                entity.Despawn();
        }

        foreach ((Entity player, PlayerName _) in stage.World.Query<PlayerName>())
        {
            player.RemoveIfPresent<Ready>();
            player.RemoveIfPresent<Loading>();
            player.RemoveIfPresent<Spectator>();
            foreach (Entity offered in player.Targets<SwapPartner>())
            {
                player.Unrelate<SwapPartner>(offered);
            }
        }

        MapChoice choice = stage.World.GetSingle<Session>().Entity.Get<MapChoice>();
        MapSnapshot map = stage.Maps.Load(choice.Id) ??
                          throw new InvalidOperationException($"The session map '{choice.Id}' no longer loads.");
        stage.World.LoadMap(map);
    }

    private static bool IsKept(Entity entity)
    {
        if (entity.Has<Session>() || entity.Has<PlayerName>())
            return true;
        if (entity.Has<ModeOption>() || entity.Has<MapOption>())
            return true;
        if (entity.Has<AdminAttempts>())
            return true;
        return entity.Has<Transient>();
    }
}
