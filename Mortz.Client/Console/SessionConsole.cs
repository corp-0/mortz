using Mortz.Client.Session;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Client.Console;

public sealed class SessionConsole : IDisposable
{
    private const int ANSWER_TIMEOUT_TICKS = 5 * SimConfig.TICK_RATE;

    private readonly ClientSession _session;
    private readonly ISessionExit _exit;
    private readonly SortedDictionary<uint, (ComponentKind Kind, int SentTick)> _pending = [];
    private readonly List<ConsoleEntry> _entries = [];
    private bool _isClaiming;
    private bool _hasSeenChallenge;
    private bool _wasAdmin;

    public SessionConsole(ClientSession session, ISessionExit exit)
    {
        _session = session;
        _exit = exit;
        _session.WorldChanged += OnWorldChanged;
        _session.Refused += OnRefused;
    }

    public IReadOnlyList<ConsoleEntry> Entries => _entries;

    public event Action<ConsoleEntry>? EntryAdded;

    public void Dispose()
    {
        _session.WorldChanged -= OnWorldChanged;
        _session.Refused -= OnRefused;
    }

    public bool MayCheat()
    {
        if (_session.Player is not { } player)
            return false;
        if (!player.Has<Admin>())
            return false;
        if (_session.World.FindSingle<Core.Components.Session>() is not { } session)
            return false;
        return session.Entity.Has<CheatRules>();
    }

    public ConsoleCompletion CreateCompletion(Func<Vec2?> cursor) =>
        new(_session.World, () => _session.Player, cursor, MayCheat);

    public void Run(string typed, Vec2? cursor)
    {
        Add(new ConsoleNote(ConsoleLine.Redact(typed), ConsoleTone.TYPED));
        switch (ConsoleLine.Parse(_session.World, _session.Player, cursor, typed))
        {
            case LineError error:
                Add(new ConsoleNote(error.Reason, ConsoleTone.REFUSED));
                break;
            case CommandLine line:
                Send(line);
                break;
            case InspectLine inspect:
                Inspect(inspect.Entity);
                break;
            case AdminLine admin:
                ClaimAdmin(admin.Password);
                break;
            case HelpLine:
                ListVerbs();
                break;
            case ClearLine:
                _entries.Clear();
                EntryAdded?.Invoke(new ConsoleCleared());
                break;
            case QuitLine:
                _exit.LeaveSession("Left the server.");
                break;
        }
    }

    private void Send(CommandLine line)
    {
        foreach (ComponentValue command in line.Commands)
        {
            uint seq = _session.Send(command);
            _pending[seq] = (command.Kind(), _session.World.Tick);
        }
    }

    private void Inspect(EntityId id)
    {
        Entity entity = _session.World[id];
        if (!entity.Exists)
        {
            Add(new ConsoleNote($"no entity {id.Value}", ConsoleTone.REFUSED));
            return;
        }

        Add(new ConsoleDump(EntityDump.Of(entity)));
    }

    private void ClaimAdmin(string password)
    {
        _isClaiming = true;
        _hasSeenChallenge = false;
        _pending[_session.ClaimAdmin(password)] = (Registry.Of<ClaimAdmin>(), _session.World.Tick);
        Add(new ConsoleNote("Requesting admin challenge...", ConsoleTone.INFO));
    }

    private void ListVerbs()
    {
        bool mayCheat = MayCheat();
        foreach (ConsoleVerb verb in ConsoleVerbs.List())
        {
            if (verb.IsCheat() && !mayCheat)
                continue;
            Add(new ConsoleUsage(verb.WriteUsage(), verb.Description));
        }
    }

    private void OnRefused(uint seq, string reason)
    {
        if (!_pending.Remove(seq, out (ComponentKind Kind, int SentTick) pending))
            return;
        if (IsClaim(pending.Kind))
            _isClaiming = false;
        Add(new ConsoleNote($"{pending.Kind.Name} refused: {reason}", ConsoleTone.REFUSED));
    }

    private void OnWorldChanged(Dirty changed)
    {
        foreach (EntityId id in changed.Spawns)
        {
            Entity entity = _session.World[id];
            if (entity.Find<CheatUsed>() is not { } cheat)
                continue;
            if (_session.Player is not { } player || !entity.Relates<Actor>(player))
                continue;
            ForgetOldestCheat();
            Add(new ConsoleNote(cheat.Line, ConsoleTone.ACCEPTED));
        }

        ObserveAdmin();
        ExpireUnanswered();
    }

    private void ForgetOldestCheat()
    {
        uint? oldest = null;
        foreach ((uint seq, (ComponentKind kind, int _)) in _pending)
        {
            if (kind is not PlainKind plain || !Registry.Cheats.Contains(plain))
                continue;
            oldest = seq;
            break;
        }

        if (oldest is { } found)
            _pending.Remove(found);
    }

    private void ObserveAdmin()
    {
        if (_session.Player is not { } player)
            return;
        bool isAdmin = player.Has<Admin>();
        bool hasChallenge = player.Has<AdminChallenge>();
        if (isAdmin && !_wasAdmin && _isClaiming)
        {
            _isClaiming = false;
            Add(new ConsoleNote("Admin access granted.", ConsoleTone.ACCEPTED));
        }
        else if (_isClaiming && _hasSeenChallenge && !hasChallenge && !isAdmin)
        {
            _isClaiming = false;
            Add(new ConsoleNote("Admin authentication failed. Run admin again.", ConsoleTone.REFUSED));
        }

        if (hasChallenge)
            ForgetClaims();
        _hasSeenChallenge |= hasChallenge;
        _wasAdmin = isAdmin;
    }

    private void ForgetClaims()
    {
        List<uint> answered = [];
        foreach ((uint seq, (ComponentKind kind, int _)) in _pending)
        {
            if (IsClaim(kind))
                answered.Add(seq);
        }

        foreach (uint seq in answered)
        {
            _pending.Remove(seq);
        }
    }

    private void ExpireUnanswered()
    {
        int now = _session.World.Tick;
        List<uint> expired = [];
        foreach ((uint seq, (ComponentKind _, int sentTick)) in _pending)
        {
            if (now - sentTick >= ANSWER_TIMEOUT_TICKS)
                expired.Add(seq);
        }

        foreach (uint seq in expired)
        {
            _pending.Remove(seq, out (ComponentKind Kind, int SentTick) pending);
            if (!IsClaim(pending.Kind) || !_isClaiming)
                continue;
            _isClaiming = false;
            Add(new ConsoleNote("Admin authentication got no answer. Run admin again.", ConsoleTone.REFUSED));
        }
    }

    private static bool IsClaim(ComponentKind kind) => kind == Registry.Of<ClaimAdmin>();

    private void Add(ConsoleEntry entry)
    {
        _entries.Add(entry);
        EntryAdded?.Invoke(entry);
    }
}
