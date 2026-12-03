#if TOOLS
using Mortz.Client.Match;
using Mortz.Client.Session;

namespace Mortz.Client.E2E;

public interface IE2EClientBridge
{
    void AttachSession(ClientSession session);

    void DetachSession();

    void AttachMatch(GameView view, LocalPlayerController player);

    void DetachMatch();
}
#endif
