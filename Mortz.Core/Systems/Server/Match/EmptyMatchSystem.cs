using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Server.Presence;

namespace Mortz.Core.Systems.Server.Match;

[System(Stage.SESSION, typeof(DepartureSystem))]
internal sealed class EmptyMatchSystem : ISystem
{
    public const int TIMEOUT_TICKS = 10 * SimConfig.TICK_RATE;

    public void Run(StageContext stage)
    {
        if (stage.World.FindSingle<MatchPhase>() is not (Entity match, _))
            return;
        if (stage.World.Relations<Owner>().Count > 0)
        {
            match.RemoveIfPresent<EmptyTimer>();
            return;
        }

        if (!match.TryGet(out EmptyTimer timeout))
        {
            match.Set(new EmptyTimer(stage.Tick + TIMEOUT_TICKS));
            return;
        }

        if (timeout.Until <= stage.Tick)
            match.Set(new Closing());
    }
}
