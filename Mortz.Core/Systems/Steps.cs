using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems;

internal sealed class Steps
{
    private readonly (Stage Stage, ISystem System)[] _step = Pipelines.BuildStep();
    private readonly ISystem[] _command = Pipelines.BuildCommand();

    public void RunStep(StageContext context)
    {
        bool isPlaying = IsPlaying(context.World);
        foreach ((Stage stage, ISystem system) in _step)
        {
            if (!isPlaying && RunsOnlyWhilePlaying(stage))
                continue;
            system.Run(context);
        }
    }

    public string? Issue(StageContext context, Entity issuer, ComponentValue command, uint seq)
    {
        World world = context.World;
        string? refusal;
        using (WorldTrial trial = world.BeginTrial())
        {
            Entity entity = world.Spawn();
            command.WriteTo(entity);
            entity.Relate<Issuer>(issuer);
            foreach (ISystem system in _command)
            {
                system.Run(context);
            }

            refusal = entity.Find<Refused>()?.Reason;
            if (refusal is null)
            {
                entity.Despawn();
                trial.Keep();
                return null;
            }
        }

        Entity answer = world.Spawn();
        answer.Set(new Transient());
        answer.Set(new CommandRefused(seq, refusal));
        answer.Relate<Addressee>(issuer);
        return refusal;
    }

    private static bool RunsOnlyWhilePlaying(Stage stage) => stage > Stage.SESSION;

    private static bool IsPlaying(World world) =>
        world.FindSingle<MatchPhase>() is (_, MatchPhase { Kind: MatchPhaseKind.PLAYING });
}
