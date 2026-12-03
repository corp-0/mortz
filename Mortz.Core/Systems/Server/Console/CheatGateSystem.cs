using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Systems.Server.Administration;

namespace Mortz.Core.Systems.Server.Console;

[System(Stage.COMMAND, typeof(AdminGateSystem))]
internal sealed class CheatGateSystem : ISystem
{
    public void Run(StageContext stage)
    {
        if (stage.World.GetSingle<Session>().Entity.Has<CheatRules>())
            return;
        RefuseCheats refusal = new(stage.World);
        foreach (PlainKind kind in Registry.Cheats)
        {
            kind.Accept(refusal);
        }
    }

    private sealed class RefuseCheats(World world) : IKindVisitor
    {
        public void Visit<T>(PlainKind<T> kind) where T : struct
        {
            foreach ((Entity command, T _) in world.QueryWithout<Refused, T>())
            {
                command.Set(new Refused("Cheats are off on this server."));
            }
        }
    }
}
