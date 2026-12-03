using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;

namespace Mortz.Core.Systems.Server.Administration;

[System(Stage.COMMAND, typeof(AdminGateSystem))]
internal sealed class EditModeSystem : ISystem
{
    private const string CUSTOM_MODE = "Custom";

    public void Run(StageContext stage)
    {
        World world = stage.World;
        foreach ((Entity command, EditMode edit) in world.QueryWithout<Refused, EditMode>())
        {
            if (world.FindSingle<MatchPhase>() is not null)
            {
                command.Set(new Refused("Settings change only in the lobby."));
                continue;
            }

            if (FindMode(world, edit.Id) is not { } mode)
            {
                command.Set(new Refused($"There is no mode '{edit.Id}'."));
                continue;
            }

            MatchConfigSnapshot next = new(mode.Get<ModeRulesSetting>().Value, mode.Get<PhysicsSetting>().Value,
                mode.Get<CombatSetting>().Value);
            IReadOnlyList<string> errors = next.ToMutable().Errors(world.Zones);
            if (errors.Count > 0)
            {
                command.Set(new Refused(string.Join(" ", errors)));
                continue;
            }

            Entity session = world.GetSingle<Session>().Entity;
            string before = FindModeName(world, session.Get<ModeRulesSetting>().Value);
            session.Set(new ModeRulesSetting(next.Rules));
            session.Set(new PhysicsSetting(next.Physics));
            session.Set(new CombatSetting(next.Combat));
            string after = FindModeName(world, next.Rules);
            if (before == after)
                continue;
            Entity changed = world.Spawn();
            changed.Set(new Transient());
            changed.Set(new SettingsChanged([new LobbySettingDelta("Mode", before, after)]));
            changed.Relate<Actor>(command.GetTarget<Issuer>());
        }
    }

    private static Entity? FindMode(World world, string id)
    {
        foreach ((Entity mode, ModeOption option) in world.Query<ModeOption>())
        {
            if (option.Id == id)
                return mode;
        }

        return null;
    }

    private static string FindModeName(World world, ModeRulesSnapshot rules)
    {
        string? found = null;
        foreach ((Entity _, ModeOption option, ModeRulesSetting optionRules) in world.Query<ModeOption, ModeRulesSetting>())
        {
            if (!GameModes.IsSameMode(optionRules.Value, rules))
                continue;
            if (found is not null)
                return CUSTOM_MODE;
            found = option.Name;
        }

        return found ?? CUSTOM_MODE;
    }
}
