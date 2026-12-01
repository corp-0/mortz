using Mortz.Core.Features;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Match.Scoring;
using Mortz.Core.Sim;
using Mortz.Core.Terrain;
using Mortz.Protocol.Net.Stats;
using Mortz.Server;
using Mortz.Server.Hooks;
using Mortz.Server.Match;
using Mortz.Server.Phases;
using Mortz.Server.Players;
using Mortz.Server.Wins;
using Serilog.Core;
using Xunit;

namespace Mortz.Runtime.Tests.Server;

public class WinsServiceTests
{
    private readonly RecordingTransport _transport = new();
    private readonly FeatureScope _scope = new("server");
    private readonly Roster _roster = new();
    private readonly WinsService _wins;

    public WinsServiceTests()
    {
        _wins = new WinsService(_scope, _roster, new ReadyLink(_transport), Logger.None);
    }

    [Fact]
    public void WinsAccumulatePerPeer()
    {
        Player seven = new(7, "seven");
        _roster.Add(seven);
        _roster.Add(new Player(8, "eight"));
        Player nine = new(9, "nine");
        _roster.Add(nine);

        _wins.Record([seven]);
        _wins.Record([seven]);
        _wins.Record([nine]);

        Assert.Empty(_transport.Messages);
        Dictionary<int, int> table = LoadLobby(seven);
        Assert.Equal(2, table[7]);
        Assert.Equal(1, table[9]);
        Assert.Equal(0, table[8]);
    }

    [Fact]
    public void LeavingDeletesTheTally()
    {
        Player seven = new(7, "seven");
        _roster.Add(seven);
        _wins.Record([seven]);
        Assert.Equal(1, LoadLobby(seven)[7]);

        _roster.Leave(7);
        _scope.Forget(seven);

        Player rejoined = new(7, "seven");
        _roster.Add(rejoined);
        Assert.Equal(0, LoadLobby(rejoined)[7]);
    }

    [Fact]
    public void OnlyALobbyLoadSendsTheTable()
    {
        Player seven = new(7, "seven");
        _roster.Add(seven);

        _wins.Load(seven, new PhaseLoad(ServerPhaseKind.MATCH, 2, Initial: true));

        Assert.Empty(_transport.Messages);
    }

    [Fact]
    public void RecordsTheWinnersOfTheCompletedMatch()
    {
        Player winner = new(1, "winner");
        _roster.Add(winner);
        Player victim = new(2, "victim");
        _roster.Add(victim);
        MatchRuntime runtime = new(
            new TerrainMask(128, 128, (_, _) => false, (_, _) => false),
            new MatchConfig
            {
                Rules = new ModeRules
                {
                    EndCondition = new ScoreTargetRules { Target = 1 },
                    SuicidePenalty = SuicidePenalty.REWARD_CLOSEST_ENEMY,
                    SpawnImmunity = 0,
                },
            },
            victoryLapTicks: 3,
            new FeatureScope("match"),
            generation: 2,
            [new SpawnPoint(new Vec2(10, 32)), new SpawnPoint(new Vec2(40, 32))]);
        runtime.Seat(winner);
        runtime.Seat(victim);
        runtime.World.QueueDamage(victim.PeerId, byte.MaxValue);
        MatchUpdate update = runtime.Advance(default);

        _wins.MatchUpdated(update);

        Dictionary<int, int> table = LoadLobby(winner);
        Assert.Equal(1, table[winner.PeerId]);
        Assert.Equal(0, table[victim.PeerId]);
    }

    private Dictionary<int, int> LoadLobby(Player player)
    {
        _wins.Load(player, new PhaseLoad(ServerPhaseKind.LOBBY, 2, Initial: false));
        SessionWinsMsg message = _transport.Messages
            .Select(sent => sent.Message)
            .OfType<SessionWinsMsg>()
            .Last();
        Dictionary<int, int> table = new();
        foreach (PeerWins row in message.Rows)
        {
            table[row.PeerId] = row.Wins;
        }
        return table;
    }
}
