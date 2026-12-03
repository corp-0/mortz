namespace Mortz.Server;

public interface IGameFrames
{
    void Inputs(int peerId, byte[] packet);

    void Command(int peerId, byte[] frame);
}
