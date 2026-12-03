using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Lobby;

[System(Stage.COMMAND)]
internal sealed class SwapOfferSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity command, OfferSwap offer) in stage.World.Query<OfferSwap>())
        {
            Entity from = command.GetTarget<Issuer>();
            Entity to = stage.World[offer.Target];
            if (stage.World.FindSingle<MatchPhase>() is not null || !to.Exists || !to.Has<PlayerName>())
            {
                command.Set(new Refused("Nobody to swap with."));
                continue;
            }

            Entity? fromTeam = from.FindTarget<Squad>();
            Entity? toTeam = to.FindTarget<Squad>();
            if (fromTeam is not { } giving || toTeam is not { } taking || giving == taking)
            {
                command.Set(new Refused("Swaps need two players on opposite teams."));
                continue;
            }

            Answer(from, giving, to, taking);
        }
    }

    private static void Answer(Entity from, Entity fromTeam, Entity to, Entity toTeam)
    {
        if (from.Relates<SwapPartner>(to))
        {
            from.Unrelate<SwapPartner>(to);
            return;
        }

        if (to.Relates<SwapPartner>(from))
        {
            from.Unrelate<Squad>(fromTeam);
            from.Relate<Squad>(toTeam);
            to.Unrelate<Squad>(toTeam);
            to.Relate<Squad>(fromTeam);
            to.Unrelate<SwapPartner>(from);
            return;
        }

        foreach (Entity previous in from.Targets<SwapPartner>())
        {
            from.Unrelate<SwapPartner>(previous);
        }

        from.Relate<SwapPartner>(to);
    }
}
