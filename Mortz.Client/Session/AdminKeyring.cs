using System.Security.Cryptography;
using System.Text;
using Mortz.Core.Auth;
using Mortz.Protocol.Net;

namespace Mortz.Client.Session;

public sealed class AdminKeyring
{
    private byte[]? _password;
    private byte[]? _pendingKey;
    private byte[]? _key;
    private byte[]? _answered;
    private ulong _sequence;

    public bool IsAdmin => _key is not null;

    public void Begin(string password)
    {
        Clear();
        _password = Encoding.UTF8.GetBytes(password);
    }

    public byte[]? TryAnswer(int player, byte[] challenge)
    {
        if (_password is null || challenge.Length != AdminCrypto.CHALLENGE_BYTES)
            return null;
        if (_answered is not null && _answered.AsSpan().SequenceEqual(challenge))
            return null;
        _answered = challenge;
        byte[] passwordKey = AdminCrypto.DerivePasswordKey(_password, challenge);
        CryptographicOperations.ZeroMemory(_password);
        _password = null;
        byte[] proof = AdminCrypto.ComputeProof(passwordKey, player, challenge);
        _pendingKey = AdminCrypto.DeriveSessionKey(passwordKey, player, challenge);
        CryptographicOperations.ZeroMemory(passwordKey);
        return proof;
    }

    public void Observe(bool isAdmin)
    {
        if (isAdmin && _pendingKey is not null)
        {
            Forget(ref _key);
            _key = _pendingKey;
            _pendingKey = null;
            _sequence = 0;
            return;
        }

        if (!isAdmin && _pendingKey is null)
            Forget(ref _key);
    }

    public AdminSignature? TrySign(int player, byte[] payload)
    {
        if (_key is null)
            return null;
        _sequence++;
        byte[] tag = AdminCrypto.ComputeCommandTag(_key, player, _sequence, CommandFrames.ADMIN_ACTION, payload);
        return new AdminSignature(_sequence, tag);
    }

    public void Clear()
    {
        Forget(ref _password);
        Forget(ref _pendingKey);
        Forget(ref _key);
        _answered = null;
        _sequence = 0;
    }

    private static void Forget(ref byte[]? secret)
    {
        if (secret is not null)
            CryptographicOperations.ZeroMemory(secret);
        secret = null;
    }
}
