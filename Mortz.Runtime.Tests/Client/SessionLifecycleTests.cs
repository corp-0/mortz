using Mortz.Client.Session;
using Xunit;

namespace Mortz.Runtime.Tests.Client;

public class SessionLifecycleTests
{
    [Theory]
    [InlineData(ClientSessionStage.CONNECTING)]
    [InlineData(ClientSessionStage.LOADING_MATCH)]
    [InlineData(ClientSessionStage.PLAYING)]
    public void WaitingCancelsMatchEntryAndAcceptsOnlyTheNextLobby(ClientSessionStage stage)
    {
        SessionLifecycle session = new();
        session.TryBeginConnecting();
        if (stage != ClientSessionStage.CONNECTING)
        {
            session.TryBeginMatchLoad();
        }
        if (stage == ClientSessionStage.PLAYING)
        {
            session.TryEnterMatch();
        }
        Assert.True(session.TryWaitForLobby());
        Assert.Equal(ClientSessionStage.WAITING_FOR_LOBBY, session.Stage);
        Assert.False(session.TryBeginConnecting());
        Assert.False(session.TryBeginMatchLoad());
        Assert.False(session.TryEnterMatch());
        Assert.True(session.TryEnterLobby());
        Assert.False(session.TryWaitForLobby());
        Assert.True(session.TryBeginMatchLoad());
        Assert.True(session.TryEnterMatch());
    }

    [Fact]
    public void SessionTracksTheClientFlow()
    {
        SessionLifecycle session = new();
        Assert.Equal(ClientSessionStage.MENU, session.Stage);

        Assert.True(session.TryBeginConnecting());
        Assert.True(session.TryEnterLobby());
        Assert.True(session.TryBeginMatchLoad());
        Assert.True(session.TryEnterMatch());

        Assert.Equal(ClientSessionStage.PLAYING, session.Stage);

        session.ReturnToMenu();
        Assert.Equal(ClientSessionStage.MENU, session.Stage);
    }

    [Fact]
    public void SessionRejectsMatchMessagesWhileAtTheMenu()
    {
        SessionLifecycle session = new();

        Assert.False(session.TryBeginMatchLoad());
        Assert.False(session.TryEnterMatch());
        Assert.False(session.TryEnterLobby());
        Assert.Equal(ClientSessionStage.MENU, session.Stage);
    }

    [Fact]
    public void SessionRejectsASecondConnectionOnceAdmitted()
    {
        SessionLifecycle session = new();
        Assert.True(session.TryBeginConnecting());

        // Still at the menu waiting on the server, so a different address is fine.
        Assert.True(session.TryBeginConnecting());

        Assert.True(session.TryEnterLobby());
        Assert.False(session.TryBeginConnecting());

        Assert.True(session.TryBeginMatchLoad());
        Assert.False(session.TryBeginConnecting());

        Assert.True(session.TryEnterMatch());
        Assert.False(session.TryBeginConnecting());
        Assert.Equal(ClientSessionStage.PLAYING, session.Stage);

        session.ReturnToMenu();
        Assert.True(session.TryBeginConnecting());
    }
}
