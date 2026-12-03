using System.Text;
using Mortz.Core.Auth;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Systems.Server.Administration;
using Mortz.Protocol.Net;
using Xunit;

namespace Mortz.Runtime.Tests.Ecs;

public sealed class AdminTests : IDisposable
{
    private const string PASSWORD = "correct horse battery staple with entropy";

    private readonly TestWorld _world = new();
    private readonly Entity _session;
    private readonly Entity _player;

    public AdminTests()
    {
        _session = _world.Session();
        _session.Set(new AdminPassword(PASSWORD));
        _player = _world.Connect("alice");
        _world.Step();
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public void ARightProofGrantsAdminWithTheKeyTheClientDerives()
    {
        Assert.Null(_world.Issue(_player, new ClaimAdmin()));
        byte[] challenge = [.. _player.Get<AdminChallenge>().Value];

        Assert.Null(_world.Issue(_player, Prove(challenge, PASSWORD)));

        Assert.True(_player.Has<Admin>());
        Assert.False(_player.Has<AdminChallenge>());
        byte[] clientKey = AdminCrypto.DeriveSessionKey(Key(challenge, PASSWORD), _player.Id.Value, challenge);
        Assert.Equal(clientKey, _player.Get<AdminKey>().Value.ToArray());
    }

    [Fact]
    public void AChallengeServesOneProofAndExpires()
    {
        _world.Issue(_player, new ClaimAdmin());
        byte[] challenge = [.. _player.Get<AdminChallenge>().Value];

        Assert.Null(_world.Issue(_player, Prove(challenge, "wrong password")));
        Assert.NotNull(_world.Issue(_player, Prove(challenge, PASSWORD)));
        Assert.False(_player.Has<Admin>());

        _world.Issue(_player, new ClaimAdmin());
        challenge = [.. _player.Get<AdminChallenge>().Value];
        _world.Step(AdminClaimSystem.CHALLENGE_TICKS);
        Assert.NotNull(_world.Issue(_player, Prove(challenge, PASSWORD)));
        Assert.False(_player.Has<Admin>());
    }

    [Fact]
    public void ANewClaimDropsTheGrant()
    {
        _world.Issue(_player, new ClaimAdmin());
        _world.Issue(_player, Prove([.. _player.Get<AdminChallenge>().Value], PASSWORD));
        Assert.True(_player.Has<Admin>());

        _world.Issue(_player, new ClaimAdmin());

        Assert.False(_player.Has<Admin>());
        Assert.False(_player.Has<AdminKey>());
    }

    [Fact]
    public void ClaimsFailClosedWhenDisabledOrRateLimitedEvenAcrossReconnects()
    {
        for (int i = 0; i < AdminClaimSystem.MAX_ATTEMPTS; i++)
        {
            Assert.Null(_world.Issue(_player, new ClaimAdmin()));
        }

        Assert.NotNull(_world.Issue(_player, new ClaimAdmin()));
        _world.Disconnect(_player);
        _world.Step();
        Entity returning = _world.Connect("alice");
        _world.Step();
        Assert.NotNull(_world.Issue(returning, new ClaimAdmin()));
        _world.Step(AdminClaimSystem.ATTEMPT_REFILL_TICKS);
        Assert.Null(_world.Issue(returning, new ClaimAdmin()));

        Entity bob = _world.Connect("bob");
        _world.Step();
        _session.Set(new AdminPassword(""));
        Assert.NotNull(_world.Issue(bob, new ClaimAdmin()));
    }

    [Fact]
    public void ASignedCommandOutlivesALostOneButNeverRunsTwice()
    {
        using LoopbackRig rig = new();
        LoopbackRig.RigClient alice = rig.Join("alice");
        alice.Session.ClaimAdmin(LoopbackRig.PASSWORD);
        rig.Step(10);
        int cheats = 0;
        rig.Host.AfterStep = world => cheats += world.Query<CheatUsed>().Count;

        byte[] lost = Sign(alice, "lost");
        byte[] kept = Sign(alice, "kept");
        rig.Host.Command(alice.PeerId, kept);
        rig.Host.Command(alice.PeerId, kept);
        rig.Host.Command(alice.PeerId, lost);
        rig.Step();

        Assert.Equal(1, cheats);
        Assert.Equal("kept", alice.ServerPlayer.Get<PlayerName>().Value);
    }

    private static byte[] Sign(LoopbackRig.RigClient client, string name)
    {
        ComponentValue rename = new ComponentValue<SetComponent>(new SetComponent(client.Player.Id,
            new HeldComponent(nameof(PlayerName)), new ComponentFields($"{{\"Value\": \"{name}\"}}")));
        AdminSignature? signature =
            client.Session.Admin.TrySign(client.Player.Id.Value, CommandFrames.SignablePayload(rename));
        return CommandFrames.Encode(new CommandFrame(0, rename, signature));
    }

    private ProveAdmin Prove(byte[] challenge, string password) =>
        new([.. AdminCrypto.ComputeProof(Key(challenge, password), _player.Id.Value, challenge)]);

    private static byte[] Key(byte[] challenge, string password) =>
        AdminCrypto.DerivePasswordKey(Encoding.UTF8.GetBytes(password), challenge);
}
