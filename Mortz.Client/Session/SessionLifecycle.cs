namespace Mortz.Client.Session;

public sealed class SessionLifecycle
{
    public ClientSessionStage Stage { get; private set; } = ClientSessionStage.MENU;

    public bool TryBeginConnecting()
    {
        if (Stage is not (ClientSessionStage.MENU or ClientSessionStage.CONNECTING))
            return false;
        Stage = ClientSessionStage.CONNECTING;
        return true;
    }

    public bool TryWaitForLobby()
    {
        if (Stage is ClientSessionStage.MENU
            or ClientSessionStage.LOBBY
            or ClientSessionStage.WAITING_FOR_LOBBY)
        {
            return false;
        }
        Stage = ClientSessionStage.WAITING_FOR_LOBBY;
        return true;
    }

    public bool TryEnterLobby()
    {
        if (Stage == ClientSessionStage.MENU)
            return false;
        Stage = ClientSessionStage.LOBBY;
        return true;
    }

    public bool TryBeginMatchLoad()
    {
        if (Stage is not (ClientSessionStage.CONNECTING or ClientSessionStage.LOBBY))
            return false;
        Stage = ClientSessionStage.LOADING_MATCH;
        return true;
    }

    public bool TryEnterMatch()
    {
        if (Stage != ClientSessionStage.LOADING_MATCH)
            return false;
        Stage = ClientSessionStage.PLAYING;
        return true;
    }

    public void ReturnToMenu() => Stage = ClientSessionStage.MENU;
}
