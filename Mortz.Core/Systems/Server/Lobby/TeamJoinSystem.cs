using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Teams;

namespace Mortz.Core.Systems.Server.Lobby;

[System(Stage.COMMAND)]
internal sealed class TeamJoinSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity command, JoinTeam join) in stage.World.Query<JoinTeam>())
        {
            Entity player = command.GetTarget<Issuer>();
            Entity team = stage.World[join.Team];
            if (FindRefusal(stage.World, player, team) is { } reason)
            {
                command.Set(new Refused(reason));
                continue;
            }

            if (player.FindTarget<Squad>() is { } previous)
                player.Unrelate<Squad>(previous);
            player.Relate<Squad>(team);
        }
    }

    private static string? FindRefusal(World world, Entity player, Entity team)
    {
        if (world.FindSingle<MatchPhase>() is not null)
            return "The lobby is closed while a match runs.";
        if (!world.GetSingle<Session>().Entity.Get<ModeRulesSetting>().Value.Teams)
            return "Teams are off.";
        if (!team.Exists || !team.Has<TeamSide>())
            return "There is no such team.";
        if (player.Relates<Squad>(team))
            return "You are already on that team.";
        int players = world.Query<PlayerName>().Count;
        if (team.TargetedBy<Squad>().Count >= TeamRules.SlotsPerTeam(players))
            return "That team is full.";
        return null;
    }
}
