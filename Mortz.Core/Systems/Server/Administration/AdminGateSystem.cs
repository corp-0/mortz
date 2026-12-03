using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Administration;

[System(Stage.COMMAND)]
internal sealed class AdminGateSystem : ISystem
{
    public void Run(StageContext stage)
    {
        RefuseOutsiders refusal = new(stage.World);
        foreach (PlainKind kind in Registry.AdminCommands)
        {
            kind.Accept(refusal);
        }
    }

    private sealed class RefuseOutsiders(World world) : IKindVisitor
    {
        public void Visit<T>(PlainKind<T> kind) where T : struct
        {
            foreach ((Entity command, T _) in world.Query<T>())
            {
                Entity issuer = command.GetTarget<Issuer>();
                if (!issuer.Has<Admin>())
                    command.Set(new Refused("Only an admin can do that."));
            }
        }
    }
}
