using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Systems.Server.Lobby;
using Mortz.Core.Systems.Server.Presence;

namespace Mortz.Core.Systems.Server.Match;

[System(Stage.SESSION, typeof(TeamSystem), typeof(ArrivalSystem))]
internal sealed class SeatingSystem : ISystem
{
    public void Run(StageContext stage)
    {
        World world = stage.World;
        if (world.FindSingle<MatchPhase>() is (Entity match, _))
        {
            SeatRequestedPlayers(world, match);
            return;
        }

        DropSeatRequests(world);
        IReadOnlyList<(Entity Entity, PlayerName A)> players = world.Query<PlayerName>();
        if (players.Count == 0)
            return;
        foreach ((Entity player, PlayerName _) in players)
        {
            if (!player.Has<Ready>())
                return;
        }

        SpawnMatch(world);
        foreach ((Entity team, TeamSide _) in world.Query<TeamSide>())
        {
            team.Set(new Kills(0));
            team.Set(new DeathCount(0));
        }

        foreach ((Entity player, PlayerName _) in players)
        {
            SpawnBody(world, player);
            player.Set(new Loading());
        }
    }

    private static void SeatRequestedPlayers(World world, Entity match)
    {
        bool isTeams = match.Get<ModeRulesSetting>().Value.Teams;
        foreach ((Entity player, SeatRequested _) in world.Query<SeatRequested>())
        {
            player.Remove<SeatRequested>();
            if (isTeams && player.FindTarget<Squad>() is null)
                player.Set(new Spectator());
            else
                SpawnBody(world, player);
        }
    }

    private static void DropSeatRequests(World world)
    {
        foreach ((Entity player, SeatRequested _) in world.Query<SeatRequested>())
        {
            player.Remove<SeatRequested>();
        }
    }

    private static void SpawnBody(World world, Entity player)
    {
        Entity body = world.Spawn();
        body.Relate<Owner>(player);
        body.Set(new SpawnRequested());
    }

    private static void SpawnMatch(World world)
    {
        Entity session = world.GetSingle<Session>().Entity;
        Entity match = world.Spawn();
        match.Set(new MatchPhase(MatchPhaseKind.LOADING));
        match.Set(session.Get<ModeRulesSetting>());
        match.Set(session.Get<PhysicsSetting>());
        match.Set(session.Get<CombatSetting>());
        match.Set(session.Get<MapChoice>());
        match.Set(session.Get<VictoryLapLength>());
    }
}
