#if TOOLS
using Mortz.Client.Match;
using Mortz.Client.Session;

namespace Mortz.Client.E2E;

public sealed class NullE2EClientBridge : IE2EClientBridge
{
    public void AttachSession(ClientSession session)
    {
    }

    public void DetachSession()
    {
    }

    public void AttachMatch(GameView view, LocalPlayerController player)
    {
    }

    public void DetachMatch()
    {
    }
}
#endif
