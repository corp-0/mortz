using System.Security.Cryptography;
using System.Text;
using Mortz.Core.Auth;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Administration;

[System(Stage.COMMAND, typeof(AdminClaimSystem))]
internal sealed class AdminProofSystem : ISystem
{
    public void Run(StageContext stage)
    {
        World world = stage.World;
        foreach ((Entity command, ProveAdmin prove) in world.Query<ProveAdmin>())
        {
            Entity player = command.GetTarget<Issuer>();
            if (!player.TryGet(out AdminChallenge challenge))
            {
                command.Set(new Refused("No admin challenge is active. Run admin again."));
                continue;
            }

            player.Remove<AdminChallenge>();
            string password = world.GetSingle<Session>().Entity.Find<AdminPassword>()?.Value ?? "";
            if (password.Length == 0)
                continue;
            if (prove.Proof.Length != AdminCrypto.TAG_BYTES)
                continue;
            byte[] sessionKey = TryDeriveSessionKey(password, player.Id.Value, challenge.Value.AsSpan(),
                prove.Proof.AsSpan());
            if (sessionKey.Length == 0)
                continue;
            player.Set(new AdminKey([.. sessionKey]));
            CryptographicOperations.ZeroMemory(sessionKey);
            player.Set(new AdminSequence(0));
            player.Set(new Admin());
        }
    }

    private static byte[] TryDeriveSessionKey(string password, int peerId, ReadOnlySpan<byte> challenge,
        ReadOnlySpan<byte> proof)
    {
        byte[] passwordUtf8 = Encoding.UTF8.GetBytes(password);
        byte[] passwordKey = AdminCrypto.DerivePasswordKey(passwordUtf8, challenge);
        CryptographicOperations.ZeroMemory(passwordUtf8);
        byte[] expected = AdminCrypto.ComputeProof(passwordKey, peerId, challenge);
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(expected, proof))
                return [];
            return AdminCrypto.DeriveSessionKey(passwordKey, peerId, challenge);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(expected);
            CryptographicOperations.ZeroMemory(passwordKey);
        }
    }
}
