namespace Mortz.Core.Match.Scoring;

/// <summary>Who a match outcome names: a single player, or a whole team.</summary>
public abstract record Victor
{
    private Victor()
    {
    }

    public sealed record Player : Victor
    {
        public Player(int id)
        {
            if (id <= 0)
                throw new ArgumentOutOfRangeException(nameof(id));
            Id = id;
        }

        public int Id { get; }
    }

    public sealed record Team(Teams.Team Value) : Victor;
}
