using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Teams;
using Mortz.Core.Systems.Server.Match;

namespace Mortz.Core.Systems.Server.Lobby;

[System(Stage.SESSION, typeof(ReturnToLobbySystem))]
internal sealed class TeamSystem : ISystem
{
    public void Run(StageContext stage)
    {
        World world = stage.World;
        if (world.FindSingle<MatchPhase>() is (Entity match, _))
        {
            if (match.Get<ModeRulesSetting>().Value.Teams)
                Deal(world, isSeatOnly: true);
            return;
        }

        Entity session = world.GetSingle<Session>().Entity;
        if (session.Get<ModeRulesSetting>().Value.Teams)
        {
            SpawnMissingTeams(world);
            Deal(world, isSeatOnly: false);
        }
        else
        {
            DespawnTeams(world);
        }

        PruneOffers(world);
    }

    private static void SpawnMissingTeams(World world)
    {
        List<Team> present = [];
        foreach ((Entity _, TeamSide side) in world.Query<TeamSide>())
        {
            present.Add(side.Value);
        }

        foreach (Team team in Teams.All)
        {
            if (present.Contains(team))
                continue;
            Entity side = world.Spawn();
            side.Set(new TeamSide(team));
        }
    }

    private static void Deal(World world, bool isSeatOnly)
    {
        foreach ((Entity player, PlayerName _) in world.Query<PlayerName>())
        {
            if (player.FindTarget<Squad>() is not null)
                continue;
            if (isSeatOnly && !player.Has<SeatRequested>())
                continue;
            if (FindSmallestTeam(world) is not { } team)
                continue;
            player.Relate<Squad>(team);
        }
    }

    private static Entity? FindSmallestTeam(World world)
    {
        Entity? smallest = null;
        int fewest = int.MaxValue;
        foreach ((Entity team, TeamSide _) in world.Query<TeamSide>())
        {
            int members = team.TargetedBy<Squad>().Count;
            if (members >= fewest)
                continue;
            smallest = team;
            fewest = members;
        }

        return smallest;
    }

    private static void DespawnTeams(World world)
    {
        foreach ((Entity team, TeamSide _) in world.Query<TeamSide>())
        {
            team.Despawn();
        }
    }

    private static void PruneOffers(World world)
    {
        foreach ((Entity from, Entity to) in world.Relations<SwapPartner>())
        {
            Entity? fromTeam = from.FindTarget<Squad>();
            Entity? toTeam = to.FindTarget<Squad>();
            if (fromTeam is null || toTeam is null || fromTeam == toTeam)
                from.Unrelate<SwapPartner>(to);
        }
    }
}
