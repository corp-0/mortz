using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Core.Systems;
using Mortz.Core.Terrain;
using Mortz.Protocol.Input;
using Mortz.Protocol.Net;

namespace Mortz.Client.Session;

public interface IClientLink
{
    void Send(byte[] frame, bool isReliable);
}

public sealed class ClientSession(IClientLink link, IMapSource maps) : IDisposable
{
    public const int DELTA_HOLD_TICKS = 6;
    public const int MAX_UNACKED_INPUTS = 128;

    private readonly ISystem[] _prediction = Pipelines.BuildPrediction();
    private readonly List<(int Due, WorldDelta Delta)> _heldDeltas = [];
    private readonly SortedDictionary<int, PlayerInput> _unacked = [];
    private readonly List<(int Seq, PlayerInput Input)> _sent = [];
    private readonly MemoryStream _deltaParts = new();
    private WorldTrial? _trial;
    private EntityId? _player;
    private uint _nextCommandSeq = 1;
    private int _frameTick;
    private (int Tick, Vec2 Position)? _beforeUpdate;

    public World World { get; } = new(isReplica: true);

    public PositionHistory History { get; } = new();

    public AdminKeyring Admin { get; } = new();

    public Entity? Player => _player is { } id && World[id].Exists ? World[id] : null;

    public bool IsProjected { get; private set; }

    public int AckTick { get; private set; }

    public int PredictedTick { get; private set; }

    public int NextSeq { get; private set; }

    public event Action<Vec2>? Corrected;

    public event Action<Dirty>? WorldChanged;

    public event Action<IReadOnlyList<TerrainCarved>>? TerrainTouched;

    public event Action<uint, string>? Refused;

    public void Admit(int player) => _player = new EntityId(player);

    public void Receive(ReadOnlySpan<byte> frame)
    {
        switch (WireFrame.KindOf(frame))
        {
            case WireKind.DELTA_PART:
                AppendDeltaPart(frame[1..]);
                break;
            case WireKind.DELTA:
                ApplyDelta(ChangeCodec.DecodeDelta(JoinDeltaParts(frame[1..])));
                break;
            case WireKind.STATE:
                ApplyFrame(ChangeCodec.DecodeFrame(frame[1..]));
                break;
        }
    }

    public void Tick(PlayerInput input)
    {
        int seq = NextSeq++;
        _sent.Add((seq, input));
        if (_sent.Count > NetConfig.INPUT_REDUNDANCY)
            _sent.RemoveAt(0);
        bool hasRoomToPredict = _unacked.Count < MAX_UNACKED_INPUTS;
        if (hasRoomToPredict && IsPlaying() && FindSpawnedBody() is { } body)
        {
            _unacked[seq] = input;
            _trial ??= World.BeginTrial();
            PredictTick(body, seq, input);
        }

        ReleaseOverdueDeltas();
        PublishTerrain();
        if ((seq + 1) % NetConfig.TICKS_PER_INPUT_PACKET == 0)
            link.Send(WireFrame.Inputs(InputPacket.Encode([.. _sent], AckTick)), false);
    }

    public uint Send<TCommand>(TCommand command) where TCommand : struct =>
        Send(new ComponentValue<TCommand>(command));

    public uint Send(ComponentValue command)
    {
        uint seq = _nextCommandSeq++;
        AdminSignature? signature = null;
        if (Registry.AdminCommands.Contains((PlainKind)command.Kind()) && _player is { } player)
            signature = Admin.TrySign(player.Value, CommandFrames.SignablePayload(command));
        link.Send(CommandFrames.Encode(new CommandFrame(seq, command, signature)), true);
        return seq;
    }

    public uint ClaimAdmin(string password)
    {
        Admin.Begin(password);
        return Send(new ClaimAdmin());
    }

    public void Dispose()
    {
        Admin.Clear();
        _deltaParts.Dispose();
        World.Dispose();
    }

    private void AppendDeltaPart(ReadOnlySpan<byte> part)
    {
        if (_deltaParts.Length + part.Length > WireFrame.MAX_DELTA_BYTES)
            throw new InvalidDataException($"A delta exceeds {WireFrame.MAX_DELTA_BYTES} bytes.");
        _deltaParts.Write(part);
    }

    private ReadOnlySpan<byte> JoinDeltaParts(ReadOnlySpan<byte> last)
    {
        if (_deltaParts.Length == 0)
            return last;
        AppendDeltaPart(last);
        byte[] whole = _deltaParts.ToArray();
        _deltaParts.SetLength(0);
        return whole;
    }

    private void ApplyDelta(WorldDelta delta)
    {
        if (!IsProjected)
        {
            ApplyProjection(delta);
            return;
        }

        if (delta.Tick > _frameTick || _heldDeltas.Count > 0)
        {
            _heldDeltas.Add((NextSeq + DELTA_HOLD_TICKS, delta));
            return;
        }

        CancelPrediction();
        World.Apply(delta, maps);
        AfterUpdate(World.TakeDirty());
    }

    private void ApplyProjection(WorldDelta projection)
    {
        CancelPrediction();
        World.Apply(projection, maps);
        IsProjected = true;
        World.Tick = projection.Tick;
        _frameTick = projection.Tick;
        AckTick = projection.Tick;
        AfterUpdate(World.TakeDirty() with { IsProjection = true });
    }

    private void ReleaseOverdueDeltas()
    {
        if (_heldDeltas.Count == 0 || _heldDeltas[0].Due > NextSeq)
            return;
        CancelPrediction();
        while (_heldDeltas.Count > 0 && _heldDeltas[0].Due <= NextSeq)
        {
            World.Apply(_heldDeltas[0].Delta, maps);
            _heldDeltas.RemoveAt(0);
            Publish(World.TakeDirty());
        }

        Repredict();
    }

    private void ApplyFrame(StateFrame frame)
    {
        if (!IsProjected || frame.Tick <= _frameTick)
            return;
        CancelPrediction();
        while (_heldDeltas.Count > 0 && _heldDeltas[0].Delta.Tick <= frame.Tick)
        {
            World.Apply(_heldDeltas[0].Delta, maps);
            _heldDeltas.RemoveAt(0);
            Publish(World.TakeDirty());
        }

        bool isComplete = World.ApplyFrame(frame);
        _frameTick = frame.Tick;
        World.Tick = frame.Tick;
        if (isComplete)
            AckTick = frame.Tick;
        AfterUpdate(World.TakeDirty());
    }

    private void CancelPrediction()
    {
        if (_trial is not null && FindSpawnedBody() is { } body && body.TryGet(out Position position))
            _beforeUpdate = (PredictedTick, position.Value);
        _trial?.Undo();
        _trial = null;
    }

    private void AfterUpdate(Dirty changed)
    {
        Publish(changed);
        Repredict();
    }

    private void Publish(Dirty changed)
    {
        History.Record(World);
        AnswerAdmin();
        ReportRefusals(changed);
        WorldChanged?.Invoke(changed);
    }

    private void Repredict()
    {
        PredictedTick = World.Tick;
        if (!IsPlaying() || FindSpawnedBody() is not { } body)
        {
            _unacked.Clear();
            PublishTerrain();
            return;
        }

        int ack = body.Find<InputAck>()?.Seq ?? -1;
        List<int> acked = [];
        foreach (int seq in _unacked.Keys)
        {
            if (seq <= ack)
                acked.Add(seq);
        }

        foreach (int seq in acked)
        {
            _unacked.Remove(seq);
        }

        _trial = World.BeginTrial();
        foreach ((int seq, PlayerInput input) in _unacked)
        {
            PredictTick(body, seq, input);
        }

        if (_beforeUpdate is { } before && before.Tick == PredictedTick && body.TryGet(out Position after))
            Corrected?.Invoke(before.Position - after.Value);
        _beforeUpdate = null;
        PublishTerrain();
    }

    private void PublishTerrain()
    {
        IReadOnlyList<TerrainCarved> touched = World.TakeTouchedTerrain();
        if (touched.Count > 0)
            TerrainTouched?.Invoke(touched);
    }

    private void PredictTick(Entity body, int seq, PlayerInput input)
    {
        PredictedTick++;
        StageContext context = StageContext.ForPrediction(World, PredictedTick, body);
        World.Predict(() =>
        {
            body.Set(new InputFrame(input, input, InputButtons.NONE, seq, [new ConsumedInput(seq, input)]));
            foreach (ISystem system in _prediction)
            {
                system.Run(context);
            }
        });
    }

    private void AnswerAdmin()
    {
        if (Player is not { } player)
            return;
        Admin.Observe(player.Has<Admin>());
        if (player.Find<AdminChallenge>() is not { } challenge)
            return;
        if (Admin.TryAnswer(player.Id.Value, [.. challenge.Value]) is { } proof)
            Send(new ProveAdmin([.. proof]));
    }

    private void ReportRefusals(Dirty changed)
    {
        if (Player is not { } player)
            return;
        foreach (EntityId id in changed.Entities)
        {
            Entity entity = World[id];
            if (!entity.Exists || entity.Find<CommandRefused>() is not { } refusal)
                continue;
            if (entity.Relates<Addressee>(player))
                Refused?.Invoke(refusal.Seq, refusal.Reason);
        }
    }

    private bool IsPlaying() =>
        World.FindSingle<MatchPhase>() is (_, MatchPhase { Kind: MatchPhaseKind.PLAYING });

    private Entity? FindSpawnedBody()
    {
        if (Player is not { } player)
            return null;
        if (player.Body is not { } body)
            return null;
        if (!body.Has<Position>())
            return null;
        return body;
    }
}
