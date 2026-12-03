using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;

namespace Mortz.Core.Systems.Server.Administration;

[System(Stage.COMMAND, typeof(AdminGateSystem))]
internal sealed class EditMapSystem : ISystem
{
    public void Run(StageContext stage)
    {
        World world = stage.World;
        foreach ((Entity command, EditMap edit) in world.QueryWithout<Refused, EditMap>())
        {
            if (world.FindSingle<MatchPhase>() is not null)
            {
                command.Set(new Refused("Settings change only in the lobby."));
                continue;
            }

            if (!IsOffered(world, edit.Id))
            {
                command.Set(new Refused($"There is no map '{edit.Id}'."));
                continue;
            }

            if (stage.Maps.Load(edit.Id) is not { } map)
            {
                command.Set(new Refused($"The map '{edit.Id}' failed to load."));
                continue;
            }

            Entity session = world.GetSingle<Session>().Entity;
            MatchConfigSnapshot config = new(session.Get<ModeRulesSetting>().Value, session.Get<PhysicsSetting>().Value,
                session.Get<CombatSetting>().Value);
            IReadOnlyList<string> errors = config.ToMutable().Errors(map.Zones);
            if (errors.Count > 0)
            {
                command.Set(new Refused(string.Join(" ", errors)));
                continue;
            }

            string before = session.Get<MapChoice>().Name;
            session.Set(new MapChoice(map.MapId, map.DisplayName, map.Hash));
            world.LoadMap(map);
            Entity changed = world.Spawn();
            changed.Set(new Transient());
            changed.Set(new SettingsChanged([new LobbySettingDelta("Map", before, map.DisplayName)]));
            changed.Relate<Actor>(command.GetTarget<Issuer>());
        }
    }

    private static bool IsOffered(World world, string id)
    {
        foreach ((Entity _, MapOption option) in world.Query<MapOption>())
        {
            if (option.Id == id)
                return true;
        }

        return false;
    }
}
