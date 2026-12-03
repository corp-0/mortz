using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;

namespace Mortz.Core.Systems.Server.Administration;

[System(Stage.COMMAND, typeof(AdminGateSystem))]
internal sealed class EditRulesSystem : ISystem
{
    public void Run(StageContext stage)
    {
        World world = stage.World;
        foreach ((Entity command, EditRules edit) in world.QueryWithout<Refused, EditRules>())
        {
            if (world.FindSingle<MatchPhase>() is not null)
            {
                command.Set(new Refused("Settings change only in the lobby."));
                continue;
            }

            MatchConfig next;
            try
            {
                next = MatchConfigCodec.FromBytes([.. edit.Config]);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException)
            {
                command.Set(new Refused("Those rules could not be read."));
                continue;
            }

            IReadOnlyList<string> errors = next.Errors(world.Zones);
            if (errors.Count > 0)
            {
                command.Set(new Refused(string.Join(" ", errors)));
                continue;
            }

            Entity session = world.GetSingle<Session>().Entity;
            MatchConfigSnapshot before = new(session.Get<ModeRulesSetting>().Value, session.Get<PhysicsSetting>().Value,
                session.Get<CombatSetting>().Value);
            MatchConfigSnapshot after = next.ToSnapshot();
            session.Set(new ModeRulesSetting(after.Rules));
            session.Set(new PhysicsSetting(after.Physics));
            session.Set(new CombatSetting(after.Combat));
            IReadOnlyList<LobbySettingDelta> deltas = LobbySettingsDiff.Between(before, after);
            if (deltas.Count == 0)
                continue;
            Entity changed = world.Spawn();
            changed.Set(new Transient());
            changed.Set(new SettingsChanged([.. deltas]));
            changed.Relate<Actor>(command.GetTarget<Issuer>());
        }
    }
}
