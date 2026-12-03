namespace Mortz.Core.Terrain;

public interface IMapSource
{
    public MapSnapshot? Load(string mapId);
}
