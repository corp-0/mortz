using System.Security.Cryptography;
using Mortz.Core.Auth;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Core.Systems.Server.Administration;

[System(Stage.COMMAND)]
internal sealed class AdminClaimSystem : ISystem
{
    public const int CHALLENGE_TICKS = 10 * SimConfig.TICK_RATE;
    public const double MAX_ATTEMPTS = 3;
    public const int ATTEMPT_REFILL_TICKS = 20 * SimConfig.TICK_RATE;

    public void Run(StageContext stage)
    {
        World world = stage.World;
        foreach ((Entity command, ClaimAdmin _) in world.Query<ClaimAdmin>())
        {
            Entity player = command.GetTarget<Issuer>();
            if (world.GetSingle<Session>().Entity.Find<AdminPassword>() is not { Value.Length: > 0 })
            {
                command.Set(new Refused("Admin authentication is disabled on this server."));
                continue;
            }

            string origin = player.Find<Origin>()?.Value ?? player.Id.ToString();
            ForgetRefilled(world, stage.Tick);
            Entity holder = FindAttempts(world, origin) ?? world.Spawn();
            double tokens = CountAttemptsLeft(holder, stage.Tick);
            if (tokens < 1)
            {
                command.Set(new Refused("Too many admin attempts. Try again later."));
                continue;
            }

            holder.Set(new AdminAttempts(origin, tokens - 1, stage.Tick));
            player.RemoveIfPresent<Admin>();
            player.RemoveIfPresent<AdminKey>();
            player.RemoveIfPresent<AdminSequence>();
            byte[] challenge = RandomNumberGenerator.GetBytes(AdminCrypto.CHALLENGE_BYTES);
            player.Set(new AdminChallenge([.. challenge], stage.Tick + CHALLENGE_TICKS));
        }
    }

    private static void ForgetRefilled(World world, int tick)
    {
        foreach ((Entity holder, AdminAttempts _) in world.Query<AdminAttempts>())
        {
            if (CountAttemptsLeft(holder, tick) >= MAX_ATTEMPTS)
                holder.Despawn();
        }
    }

    private static Entity? FindAttempts(World world, string origin)
    {
        foreach ((Entity holder, AdminAttempts attempts) in world.Query<AdminAttempts>())
        {
            if (attempts.Origin == origin)
                return holder;
        }

        return null;
    }

    private static double CountAttemptsLeft(Entity holder, int tick)
    {
        if (holder.Find<AdminAttempts>() is not { } attempts)
            return MAX_ATTEMPTS;
        double refilled = attempts.Tokens + (double)(tick - attempts.Tick) / ATTEMPT_REFILL_TICKS;
        return Math.Min(MAX_ATTEMPTS, refilled);
    }
}
