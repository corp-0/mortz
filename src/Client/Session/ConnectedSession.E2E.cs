#if TOOLS
using Chickensoft.AutoInject;
using Mortz.Client.E2E;

namespace Mortz.Client.Session;

public partial class ConnectedSession
{
    [Dependency] private IE2EClientBridge Bridge => this.DependOn<IE2EClientBridge>();

    partial void AttachE2E() => Bridge.AttachSession(Session);

    partial void DetachE2E() => Bridge.DetachSession();
}
#endif
