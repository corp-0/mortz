using Mortz.Client.Session;

namespace Mortz.Client.Debug;

public sealed class FakeLink : IClientLink
{
    public void Send(byte[] frame, bool isReliable)
    {
    }
}
