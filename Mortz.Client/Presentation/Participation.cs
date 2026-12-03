using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Participation;

namespace Mortz.Client.Presentation;

public static class Participation
{
    public static MatchParticipation Read(Entity? player)
    {
        if (player is not { } who || who.Has<Spectator>())
            return MatchParticipation.JipSpectator;
        if (who.Body is not { } held)
            return MatchParticipation.JipSpectator with { Seat = FindJoiningSeat(who) };
        if (!held.Has<Position>())
            return MatchParticipation.JipSpectator with { Seat = MatchSeat.PLAYER };
        if (!held.Has<Dead>())
            return MatchParticipation.Active;
        int returnTick = held.Find<RespawnTimer>()?.Until ?? -1;
        SpectateReason reason = returnTick < 0 ? SpectateReason.ELIMINATED : SpectateReason.RESPAWN;
        MatchActivity activity = held.Has<Spectating>() ? MatchActivity.SPECTATING : MatchActivity.DEATH_PRESENTATION;
        return new MatchParticipation(MatchSeat.PLAYER, activity, reason, returnTick);
    }

    private static MatchSeat FindJoiningSeat(Entity player)
    {
        if (player.World.FindSingle<Core.Components.Session>() is not (Entity session, _))
            return MatchSeat.SPECTATOR;
        if (session.Has<JoinInProgress>())
            return MatchSeat.PLAYER;
        return MatchSeat.SPECTATOR;
    }
}
