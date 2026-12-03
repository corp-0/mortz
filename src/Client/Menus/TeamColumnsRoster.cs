using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Godot;
using Mortz.Client.Session;
using Mortz.Client.Ui;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Match.Teams;
using Mortz.Extensions;

namespace Mortz.Client.Menus;

/// <summary>Team lobby roster: one colored column per team, with free slots
/// rendered as JOIN buttons that request the move (the server validates
/// capacity). Players the server has not assigned yet (a transient state
/// around the teams toggle) render full-width below the columns.</summary>
[Meta(typeof(IAutoNode))]
public partial class TeamColumnsRoster : ScrollContainer
{
    [Export] private Label _team1Header = null!;
    [Export] private Label _team2Header = null!;
    [Export] private VBoxContainer _team1Slots = null!;
    [Export] private VBoxContainer _team2Slots = null!;
    [Export] private VBoxContainer _unassigned = null!;
    [Export] private PackedScene _slotScene = null!;
    [Export] private PackedScene _joinSlotScene = null!;

    [Dependency] private ClientSession Session => this.DependOn<ClientSession>();

    private readonly Dictionary<EntityId, TeamPlayerSlot> _slots = [];
    private readonly List<Button> _team1Joins = [];
    private readonly List<Button> _team2Joins = [];

    public override void _Notification(int what) => this.Notify(what);

    public void OnReady()
    {
        _team1Header.AddThemeColorOverride("font_color", TeamColors.Blue);
        _team2Header.AddThemeColorOverride("font_color", TeamColors.Red);
    }

    public void OnResolved()
    {
        this.Subscribe(() => Session.WorldChanged += OnWorldChanged, () => Session.WorldChanged -= OnWorldChanged);
        Render();
    }

    private void OnWorldChanged(Dirty changed) => Render();

    private void Render()
    {
        if (!IsInsideTree())
            return;
        IReadOnlyList<(Entity Entity, PlayerName A)> players = Session.World.Query<PlayerName>();
        RemoveDepartedSlots(players);
        Entity? local = Session.Player;
        Team? localTeam = local is { } self ? TeamOf(self) : null;
        Dictionary<VBoxContainer, int> filled = new()
        {
            [_team1Slots] = 0,
            [_team2Slots] = 0,
            [_unassigned] = 0,
        };
        foreach ((Entity player, _) in players)
        {
            Team? team = TeamOf(player);
            bool isAcrossTheDivide = localTeam != null && team != null && team != localTeam;
            TeamPlayerSlot slot = GetOrAddSlot(player.Id);
            slot.Bind(player, local, isAcrossTheDivide);
            VBoxContainer column = ColumnFor(team);
            int index = filled[column];
            PlaceInColumn(slot, column, index);
            filled[column] = index + 1;
        }

        int capacity = TeamRules.SlotsPerTeam(players.Count);
        SyncJoinSlots(_team1Joins, _team1Slots, Team.BLUE, filled[_team1Slots], capacity, localTeam);
        SyncJoinSlots(_team2Joins, _team2Slots, Team.RED, filled[_team2Slots], capacity, localTeam);
    }

    private void RemoveDepartedSlots(IReadOnlyList<(Entity Entity, PlayerName A)> players)
    {
        HashSet<EntityId> present = [];
        foreach ((Entity player, _) in players)
        {
            present.Add(player.Id);
        }

        foreach ((EntityId id, TeamPlayerSlot slot) in _slots.ToArray())
        {
            if (present.Contains(id))
                continue;
            _slots.Remove(id);
            slot.GetParent()?.RemoveChild(slot);
            slot.QueueFree();
        }
    }

    private TeamPlayerSlot GetOrAddSlot(EntityId id)
    {
        if (_slots.TryGetValue(id, out TeamPlayerSlot? slot))
            return slot;
        slot = _slotScene.Instantiate<TeamPlayerSlot>();
        slot.SwapPressed += () => Session.Send(new OfferSwap(id));
        _slots.Add(id, slot);
        return slot;
    }

    private static void PlaceInColumn(Control slot, VBoxContainer column, int index)
    {
        Node? parent = slot.GetParent();
        if (parent != column)
        {
            parent?.RemoveChild(slot);
            column.AddChild(slot);
        }

        column.MoveChild(slot, index);
    }

    private void SyncJoinSlots(List<Button> joins, VBoxContainer column, Team team, int filled, int capacity,
        Team? localTeam)
    {
        int wanted = 0;
        if (FindTeam(team) is not null)
            wanted = Math.Max(0, capacity - filled);
        while (joins.Count < wanted)
        {
            Button join = _joinSlotScene.Instantiate<Button>();
            join.Pressed += () => RequestJoin(team);
            column.AddChild(join);
            joins.Add(join);
        }

        while (joins.Count > wanted)
        {
            Button surplus = joins[^1];
            joins.RemoveAt(joins.Count - 1);
            column.RemoveChild(surplus);
            surplus.QueueFree();
        }

        for (int i = 0; i < joins.Count; i++)
        {
            joins[i].Disabled = localTeam == team;
            column.MoveChild(joins[i], filled + i);
        }
    }

    private void RequestJoin(Team team)
    {
        if (FindTeam(team) is not { } side)
            return;
        Session.Send(new JoinTeam(side.Id));
    }

    private VBoxContainer ColumnFor(Team? team)
    {
        if (team == Team.BLUE)
            return _team1Slots;
        if (team == Team.RED)
            return _team2Slots;
        return _unassigned;
    }

    private Entity? FindTeam(Team team)
    {
        foreach ((Entity side, TeamSide value) in Session.World.Query<TeamSide>())
        {
            if (value.Value == team)
                return side;
        }

        return null;
    }

    private static Team? TeamOf(Entity player) => player.FindTarget<Squad>()?.Find<TeamSide>()?.Value;
}
