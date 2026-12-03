using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems;

[System(Stage.CLEANUP, Predicted = true)]
internal sealed class ExpirySystem : ISystem
{
    public void Run(StageContext stage)
    {
        RemoveExpired removal = new(stage);
        foreach (PlainKind kind in Registry.Timers)
        {
            kind.Accept(removal);
        }
    }

    private sealed class RemoveExpired(StageContext stage) : IKindVisitor
    {
        public void Visit<T>(PlainKind<T> kind) where T : struct
        {
            foreach ((Entity entity, T timer) in stage.World.Query<T>())
            {
                if (((IExpires)timer).Until > stage.Tick)
                    continue;
                if (!stage.IsSubject(entity))
                    continue;
                entity.Remove<T>();
            }
        }
    }
}
