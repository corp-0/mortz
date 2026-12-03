using System.Collections.Immutable;
using Mortz.Core.Components;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Sim.Modifiers;

namespace Mortz.Core.Ecs;

internal static partial class ComponentCodecs
{
    public static void WriteModeRules(BinaryWriter writer, ModeRulesSetting setting) =>
        ComponentIo.WriteBytes(writer, setting.Value.ToBytes());

    public static ModeRulesSetting ReadModeRules(BinaryReader reader) =>
        new(ModeRulesCodec.FromBytes(ComponentIo.ReadBytes(reader)).ToSnapshot());

    public static void WritePhysics(BinaryWriter writer, PhysicsSetting setting) =>
        ComponentIo.WriteBytes(writer, setting.Value.ToBytes());

    public static PhysicsSetting ReadPhysics(BinaryReader reader) =>
        new(PhysicsCodec.FromBytes(ComponentIo.ReadBytes(reader)).ToSnapshot());

    public static void WriteCombat(BinaryWriter writer, CombatSetting setting) =>
        ComponentIo.WriteBytes(writer, setting.Value.ToBytes());

    public static CombatSetting ReadCombat(BinaryReader reader) =>
        new(CombatCodec.FromBytes(ComponentIo.ReadBytes(reader)).ToSnapshot());

    public static void WriteModifierEffect(BinaryWriter writer, ModifierEffect effect)
    {
        writer.Write((byte)effect.Id);
        writer.Write(effect.Changes.Length);
        foreach (StatChange change in effect.Changes)
        {
            writer.Write((byte)change.Stat);
            writer.Write((byte)change.Op);
            writer.Write(change.Value);
        }
    }

    public static ModifierEffect ReadModifierEffect(BinaryReader reader)
    {
        ModifierId id = (ModifierId)reader.ReadByte();
        int count = ComponentIo.ReadCount(reader);
        ImmutableArray<StatChange>.Builder changes = ImmutableArray.CreateBuilder<StatChange>(count);
        for (int i = 0; i < count; i++)
        {
            Stat stat = (Stat)reader.ReadByte();
            StatOp op = (StatOp)reader.ReadByte();
            changes.Add(new StatChange(stat, op, reader.ReadSingle()));
        }

        return new ModifierEffect(id, changes.MoveToImmutable());
    }
}
