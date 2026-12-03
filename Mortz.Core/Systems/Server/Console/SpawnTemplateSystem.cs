using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Core.Terrain;

namespace Mortz.Core.Systems.Server.Console;

[System(Stage.COMMAND, typeof(CheatGateSystem))]
internal sealed class SpawnTemplateSystem : ISystem
{
    public const string SHELL = "shell";
    private const int CHEAT_SHELL_SEQ = -1;

    public void Run(StageContext stage)
    {
        foreach ((Entity command, SpawnTemplate spawn) in stage.World.QueryWithout<Refused, SpawnTemplate>())
        {
            if (TrySpawn(stage, command.GetTarget<Issuer>(), spawn) is { } refusal)
                command.Set(new Refused(refusal));
        }
    }

    private static string? TrySpawn(StageContext stage, Entity issuer, SpawnTemplate spawn)
    {
        if (spawn.Template.Name != SHELL)
            return $"There is no template {spawn.Template}; try {SHELL}.";
        if (stage.World.FindSingle<MatchPhase>() is null)
            return "No match is running.";
        TerrainMask terrain = stage.World.Terrain!;
        if (spawn.X < 0 || spawn.Y < 0 || spawn.X >= terrain.Width || spawn.Y >= terrain.Height)
            return "That spot is off the map.";
        Entity shell = stage.World.Spawn();
        shell.Set(new ShellSeq(CHEAT_SHELL_SEQ));
        shell.Set(new Position(new Vec2(spawn.X, spawn.Y)));
        shell.Set(new Velocity(new Vec2(spawn.VelocityX, spawn.VelocityY)));
        shell.Set(new ShellFuse(stage.Tick + SimConfig.MORTAR_MAX_LIFETIME_TICKS));
        shell.Relate<Shooter>(issuer);
        shell.Relate<Actor>(issuer);
        return null;
    }
}
