using System.Globalization;
using System.Reflection;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Console;

[System(Stage.COMMAND, typeof(EditComponentSystem), typeof(EditRelationSystem), typeof(DespawnEntitySystem),
    typeof(SpawnTemplateSystem), typeof(SaveScenarioSystem), typeof(LoadScenarioSystem))]
internal sealed class CheatNoticeSystem : ISystem
{
    public void Run(StageContext stage)
    {
        AnnounceCheats announce = new(stage.World);
        foreach (PlainKind kind in Registry.Cheats)
        {
            kind.Accept(announce);
        }
    }

    private static string Describe<T>(T cheat) where T : struct
    {
        List<string> words = [typeof(T).GetCustomAttribute<VerbAttribute>()?.Name ?? typeof(T).Name];
        foreach (PropertyInfo property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.PropertyType == typeof(ComponentFields))
                continue;
            words.Add(Convert.ToString(property.GetValue(cheat), CultureInfo.InvariantCulture) ?? "");
        }

        return string.Join(' ', words);
    }

    private sealed class AnnounceCheats(World world) : IKindVisitor
    {
        public void Visit<T>(PlainKind<T> kind) where T : struct
        {
            foreach ((Entity command, T cheat) in world.QueryWithout<Refused, T>())
            {
                Entity notice = world.Spawn();
                notice.Set(new Transient());
                notice.Set(new CheatUsed(Describe(cheat)));
                notice.Relate<Actor>(command.GetTarget<Issuer>());
            }
        }
    }
}
