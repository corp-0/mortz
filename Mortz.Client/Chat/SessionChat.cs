using Mortz.Client.Session;
using Mortz.Core.Chat;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Configuration;
using Mortz.Core.Text;
using Mortz.Protocol.Net;

namespace Mortz.Client.Chat;

public sealed class SessionChat : IDisposable
{
    private const string ROLL = "/roll";

    private readonly ClientSession _session;
    private readonly List<ChatLine> _lines = [];
    private readonly HashSet<uint> _sent = [];

    public SessionChat(ClientSession session)
    {
        _session = session;
        _session.WorldChanged += OnWorldChanged;
        _session.Refused += OnRefused;
    }

    public IReadOnlyList<ChatLine> Lines => _lines;

    public event Action<ChatLine>? LineAdded;

    public event Action? Cleared;

    public void Dispose()
    {
        _session.WorldChanged -= OnWorldChanged;
        _session.Refused -= OnRefused;
    }

    public bool Submit(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return false;
        string trimmed = input.Trim();
        if (string.Equals(trimmed, ROLL, StringComparison.OrdinalIgnoreCase))
        {
            _sent.Add(_session.Send(new RollDice()));
            return true;
        }

        if (!ChatTextSanitizer.TrySanitize(trimmed, out string text, out ChatRejectReason reason))
        {
            AddPrivate(reason == ChatRejectReason.TOO_LONG
                ? $"Messages are limited to {ChatLimits.MAX_BYTES} UTF-8 bytes."
                : "Message is empty.");
            return false;
        }

        _sent.Add(_session.Send(new SendChat(text)));
        return true;
    }

    public void AddPrivate(string text) => Add(new ChatLine.Private(text));

    public void AddSystem(RichText text) => Add(new ChatLine.System(text));

    public void Clear()
    {
        _lines.Clear();
        Cleared?.Invoke();
    }

    private void OnRefused(uint seq, string reason)
    {
        if (_sent.Remove(seq))
            AddPrivate(reason);
    }

    private void OnWorldChanged(Dirty changed)
    {
        foreach (EntityId id in changed.Spawns)
        {
            Entity entity = _session.World[id];
            if (Describe(entity) is { } line)
                Add(line);
            foreach (ChatLine settingsLine in DescribeSettings(entity))
            {
                Add(settingsLine);
            }
        }
    }

    private static ChatLine? Describe(Entity happening)
    {
        if (happening.Find<Said>() is { } said && happening.FindTarget<Speaker>() is { } speaker)
            return new ChatLine.Player(speaker.Id.Value, NameOf(speaker), said.Text);
        if (happening.Find<Rolled>() is { } rolled && happening.FindTarget<Speaker>() is { } roller)
            return new ChatLine.Roll(roller.Id.Value, NameOf(roller), rolled.Value);
        if (happening.Find<Joined>() is { } joined)
            return System(new RichText().Add(joined.Name, new Style().Bold()).Add(" joined the game."));
        if (happening.Find<Left>() is { } left)
            return System(new RichText().Add(left.Name, new Style().Bold()).Add(" left the game."));
        if (happening.Find<CheatUsed>() is { } cheat)
            return System(Credit(happening).Add(" cheated: ").Add(cheat.Line, new Style().Bold()));
        if (happening.Has<MatchStopped>())
            return System(Credit(happening).Add(" ended the match."));
        return null;
    }

    private static IEnumerable<ChatLine> DescribeSettings(Entity happening)
    {
        if (happening.Find<SettingsChanged>() is not { } changed)
            yield break;
        foreach (LobbySettingDelta delta in changed.Deltas)
        {
            yield return System(Credit(happening)
                .Add(" changed ")
                .Add(delta.Name, new Style().Bold())
                .Add($" {delta.Before}")
                .Add(" > ")
                .Add(delta.After));
        }
    }

    private static RichText Credit(Entity happening)
    {
        string name = happening.FindTarget<Actor>() is { } credited ? NameOf(credited) : "Someone";
        return new RichText().Add(name, new Style().Color(RichTextColor.ACID));
    }

    private static ChatLine System(RichText text) => new ChatLine.System(text);

    private static string NameOf(Entity player) => player.Find<PlayerName>()?.Value ?? "Unknown";

    private void Add(ChatLine line)
    {
        if (_lines.Count == NetConfig.MAX_CHAT_HISTORY)
            _lines.RemoveAt(0);
        _lines.Add(line);
        LineAdded?.Invoke(line);
    }
}
